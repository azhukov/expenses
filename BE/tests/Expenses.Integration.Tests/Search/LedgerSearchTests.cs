using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Integration.Tests.Search;

/// <summary>
/// Expense, line and category search over the real model and a database of its own (D7, D8 of
/// add-semantic-expense-search). Scenarios from ledger-search: "A question in English finds a line
/// printed in Montenegrin", "An abbreviation is still found by spelling", "Two spellings form one
/// group", "A repeated product is one group", "Groups are ranked by relevance", "Totals cover only
/// the requested range", "A new line is found by spelling before that", "Searching without meaning
/// search", "Lines for a chosen group", "A product word finds its category" and "Retired categories
/// are left out".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LedgerSearchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_september = new(2026, 9, 10, 9, 0, 0, DateTimeKind.Unspecified);

    private static readonly DateTime s_october = new(2026, 10, 10, 9, 0, 0, DateTimeKind.Unspecified);

    private static readonly DateOnly s_octoberFirst = new(2026, 10, 1);

    private static readonly DateOnly s_octoberLast = new(2026, 10, 31);

    private static int s_sequence;

    private string _connection = null!;

    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        _connection = await postgres.ProvisionAnother($"ledger_search_{Guid.NewGuid():N}"[..30]);
        _services = Services();
        await _services.PrepareExpensesDatabase(applyMigrations: true);
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task A_question_in_English_finds_a_line_printed_in_Montenegrin()
    {
        await RecordDistractors();
        await Record(s_october, "KAFA BARCAFFE 200G", 3.20m);
        await Refresh();

        var groups = await Search("coffee");

        Assert.Contains(groups, group => group.Description == "KAFA BARCAFFE 200G");
    }

    [Fact]
    public async Task An_abbreviation_is_still_found_by_spelling()
    {
        await RecordDistractors();
        await Record(s_october, "JOG.IMLEK 1,5L", 1.85m);
        await Refresh();

        var group = Assert.Single(await Search("jog.imlek"), group => group.Description == "JOG.IMLEK 1,5L");

        Assert.True(group.MatchedText);
    }

    [Fact]
    public async Task Two_spellings_form_one_group()
    {
        await Record(s_october, "Kafa  Barcaffe 200g", 3.20m);
        await Record(s_october, "KAFA BARCAFFE 200G", 3.20m);
        await Refresh();

        var groups = await Search("coffee");

        var group = Assert.Single(groups, group => group.Description.Contains("arcaffe", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, group.LineCount);
    }

    [Fact]
    public async Task A_repeated_product_is_one_group()
    {
        for (var purchase = 0; purchase < 6; purchase++)
        {
            await Record(s_october.AddDays(purchase), "KAFA BARCAFFE 200G", 3.20m);
        }

        await Refresh();

        var group = Assert.Single(await Search("coffee"), group => group.Description == "KAFA BARCAFFE 200G");
        Assert.Equal(6, group.LineCount);
        Assert.Equal(19.20m, group.Total);
        Assert.Equal(["BEVERAGES"], group.CategoryCodes);
        Assert.Equal(DateOnly.FromDateTime(s_october), group.FirstDate);
        Assert.Equal(DateOnly.FromDateTime(s_october.AddDays(5)), group.LastDate);
    }

    [Fact]
    public async Task Groups_are_ranked_by_relevance_and_carry_their_score()
    {
        await RecordDistractors();
        await Record(s_october, "KAFA BARCAFFE 200G", 3.20m);
        await Refresh();

        var groups = await Search("coffee");

        Assert.Equal("KAFA BARCAFFE 200G", groups[0].Description);
        Assert.All(groups, group => Assert.NotNull(group.Score));
        var coffee = groups[0].Score!.Value;
        Assert.All(groups.Skip(1), group => Assert.True(group.Score < coffee, $"{group.Description} scored {group.Score} against {coffee}."));
    }

    [Fact]
    public async Task Totals_cover_only_the_requested_range()
    {
        await Record(s_september, "KAFA BARCAFFE 200G", 3.20m);
        await Record(s_september.AddDays(1), "KAFA BARCAFFE 200G", 3.20m);
        await Record(s_october, "KAFA BARCAFFE 200G", 3.20m);
        await Record(s_october.AddDays(1), "KAFA BARCAFFE 200G", 3.20m);
        await Record(s_october.AddDays(2), "KAFA BARCAFFE 200G", 3.20m);
        await Refresh();

        var group = Assert.Single(
            await Search("coffee", s_octoberFirst, s_octoberLast),
            group => group.Description == "KAFA BARCAFFE 200G");

        Assert.Equal(3, group.LineCount);
        Assert.Equal(9.60m, group.Total);
        Assert.True(group.FirstDate >= s_octoberFirst && group.LastDate <= s_octoberLast);
    }

    [Fact]
    public async Task A_new_line_is_found_by_spelling_before_it_is_embedded()
    {
        await Record(s_october, "MLIJEKO 2.8% 1L", 1.10m);

        var group = Assert.Single(await Search("mlijeko"), group => group.Description == "MLIJEKO 2.8% 1L");

        Assert.True(group.MatchedText);
        Assert.Null(group.Score);
    }

    [Fact]
    public async Task Searching_without_meaning_search_answers_by_spelling()
    {
        await RecordDistractors();
        await Record(s_october, "MLIJEKO 2.8% 1L", 1.10m);
        await Refresh();
        await using var unavailable = Services(("Embedding:ModelPath", Path.Combine(Path.GetTempPath(), $"no-model-{Guid.NewGuid():N}")));
        using var scope = unavailable.CreateScope();

        var groups = await scope.ServiceProvider.GetRequiredService<ExpenseSearchService>().SearchGroups("mlijeko");

        var group = Assert.Single(groups);
        Assert.Equal("MLIJEKO 2.8% 1L", group.Description);
        Assert.Null(group.Score);
    }

    [Fact]
    public async Task Lines_for_a_chosen_group()
    {
        var september = await Record(s_september, "KAFA BARCAFFE 200G", 3.20m);
        var first = await Record(s_october, "KAFA BARCAFFE 200G", 3.20m);
        var second = await Record(s_october.AddDays(3), "Kafa Barcaffe 200g", 3.30m);
        await Record(s_october, "MLIJEKO 2.8% 1L", 1.10m);

        using var scope = _services.CreateScope();
        var lines = await scope.ServiceProvider.GetRequiredService<ExpenseSearchService>()
            .Lines(["KAFA BARCAFFE 200G"], s_octoberFirst, s_octoberLast);

        Assert.Equal([first, second], lines.Select(line => line.PurchaseId));
        Assert.DoesNotContain(lines, line => line.PurchaseId == september);
        var line = lines[0];
        Assert.Equal("KAFA BARCAFFE 200G", line.Description);
        Assert.Equal(3.20m, line.Amount);
        Assert.Equal(1m, line.Quantity);
        Assert.Equal("PCS", line.UnitCode);
        Assert.Equal("BEVERAGES", line.CategoryCode);
        Assert.Equal("Aroma", line.Merchant);
        Assert.Equal(DateOnly.FromDateTime(s_october), DateOnly.FromDateTime(line.OccurredAt));
    }

    [Fact]
    public async Task A_product_word_finds_its_category()
    {
        await Refresh();

        var matches = await Categories("jogurt");

        Assert.Contains(matches, match => match.Code == "DAIRY" && match.ParentCode == "GROCERIES" && match.Score is not null);
    }

    [Fact]
    public async Task Retired_categories_are_left_out_unless_asked_for()
    {
        using (var scope = _services.CreateScope())
        {
            var categories = scope.ServiceProvider.GetRequiredService<CategoryService>();
            await categories.Create("PET_FOOD", "Pet food", "GROCERIES");
            await categories.Deactivate("PET_FOOD");
        }

        await Refresh();

        Assert.DoesNotContain(await Categories("Pet food"), match => match.Code == "PET_FOOD");
        Assert.Contains(await Categories("Pet food", includeInactive: true), match => match.Code == "PET_FOOD");
    }

    private ServiceProvider Services(params (string Key, string Value)[] settings)
        => postgres.Services([($"ConnectionStrings:{Expenses.Infrastructure.ExpensesInfrastructure.ConnectionName}", _connection), .. settings]);

    private async Task RecordDistractors()
    {
        await Record(s_october, "MLIJEKO 2.8% 1L", 1.10m);
        await Record(s_october, "HLJEB BIJELI 500G", 0.90m);
        await Record(s_october, "DETERDZENT ARIEL 3L", 12.40m);
        await Record(s_october, "PIVO NIKSICKO 0,5L", 1.20m);
    }

    private async Task<long> Record(DateTime day, string description, decimal amount)
    {
        // Unique instants, because the ledger refuses the same amount twice at the same moment (D4).
        var occurredAt = day.AddSeconds(Interlocked.Increment(ref s_sequence));
        var category = description.Contains("arcaffe", StringComparison.OrdinalIgnoreCase) ? "BEVERAGES" : null;
        using var scope = _services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<PurchaseService>().Record(
            occurredAt,
            amount,
            [new ExpenseCommand(description, amount, UnitCode: "PCS", CategoryCode: category)],
            new MerchantCommand("Aroma", "02440261"));

        return result.Purchase.Id;
    }

    private async Task Refresh()
    {
        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISearchIndex>().Refresh();
    }

    private async Task<IReadOnlyList<ExpenseGroupView>> Search(string query, DateOnly? from = null, DateOnly? to = null)
    {
        using var scope = _services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ExpenseSearchService>().SearchGroups(query, from, to);
    }

    private async Task<IReadOnlyList<CategoryMatchView>> Categories(string query, bool includeInactive = false)
    {
        using var scope = _services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ExpenseSearchService>().SearchCategories(query, includeInactive);
    }
}
