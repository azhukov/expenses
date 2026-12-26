using Expenses.Application.Errors;
using Expenses.Application.Services;
using Expenses.Application.Tests.Fakes;

namespace Expenses.Application.Tests.Search;

/// <summary>
/// Scenarios from ledger-search: "An empty query" (expenses and categories), "The default size",
/// "A size out of bounds", "An inverted range is rejected" and "No texts named". A refused request
/// never reaches the search port.
/// </summary>
public sealed class ExpenseSearchServiceTests
{
    private static readonly DateOnly s_october = new(2026, 10, 1);

    private readonly RecordingLedgerSearch _search = new();

    private ExpenseSearchService Subject => new(_search, new InMemoryLedger().Reaches);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_query_is_rejected_for_expenses(string query)
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.SearchGroups(query));

        Assert.Equal(ApplicationErrors.SearchQueryRequired, error.Error.Code);
        Assert.Empty(_search.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_query_is_rejected_for_categories(string query)
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.SearchCategories(query));

        Assert.Equal(ApplicationErrors.SearchQueryRequired, error.Error.Code);
        Assert.Empty(_search.Calls);
    }

    [Fact]
    public async Task The_default_size_is_twenty_groups()
    {
        await Subject.SearchGroups("coffee");

        Assert.Equal(20, _search.LastLimit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public async Task A_size_within_bounds_is_passed_on(int limit)
    {
        await Subject.SearchGroups("coffee", limit: limit);

        Assert.Equal(limit, _search.LastLimit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task A_size_out_of_bounds_is_rejected(int limit)
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.SearchGroups("coffee", limit: limit));

        Assert.Equal(ApplicationErrors.SearchLimitInvalid, error.Error.Code);
        Assert.Equal(limit, error.Error.Fields["limit"]);
        Assert.Empty(_search.Calls);
    }

    [Fact]
    public async Task An_inverted_range_is_rejected_and_named()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(
            () => Subject.SearchGroups("coffee", from: s_october.AddDays(30), to: s_october));

        Assert.Equal(ApplicationErrors.SearchRangeInvalid, error.Error.Code);
        Assert.True(error.Error.Fields.ContainsKey("from"));
        Assert.True(error.Error.Fields.ContainsKey("to"));
        Assert.Empty(_search.Calls);
    }

    [Fact]
    public async Task A_one_day_range_is_accepted()
    {
        await Subject.SearchGroups("coffee", from: s_october, to: s_october);

        Assert.Equal(["Groups"], _search.Calls);
    }

    [Fact]
    public async Task No_texts_named_is_rejected()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Lines([]));

        Assert.Equal(ApplicationErrors.SearchTextsRequired, error.Error.Code);
        Assert.Empty(_search.Calls);
    }

    [Fact]
    public async Task Only_blank_texts_is_rejected_as_naming_none()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Lines(["  ", ""]));

        Assert.Equal(ApplicationErrors.SearchTextsRequired, error.Error.Code);
    }

    [Fact]
    public async Task Lines_reject_an_inverted_range()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(
            () => Subject.Lines(["KAFA BARCAFFE 200G"], from: s_october.AddDays(1), to: s_october));

        Assert.Equal(ApplicationErrors.SearchRangeInvalid, error.Error.Code);
    }
}
