using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Domain.Entities;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Integration.Tests.Search;

/// <summary>
/// Merchant search by meaning, beside the accent- and typo-tolerant spelling match it already had
/// (D7 of add-semantic-expense-search). Scenarios from reference-data: "A kind of shop finds its
/// merchants" and "An unmatched merchant is found by meaning". The spelling scenarios are in
/// RepositoryTests and LedgerBehaviourTests, and must keep passing unchanged.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MerchantSearchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_occurred = new(2026, 10, 5, 12, 0, 0, DateTimeKind.Unspecified);

    private static int s_sequence;

    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        string connection = await postgres.ProvisionAnother($"merchant_search_{Guid.NewGuid():N}"[..30]);
        _services = postgres.Services(($"ConnectionStrings:{Expenses.Infrastructure.ExpensesInfrastructure.ConnectionName}", connection));
        await _services.PrepareExpensesDatabase(applyMigrations: true);

        using var scope = _services.CreateScope();
        var merchants = scope.ServiceProvider.GetRequiredService<IMerchantRepository>();
        await merchants.Add(Merchant.Create("Apoteka BENU", "02000001"));
        await merchants.Add(Merchant.Create("Aroma Market", "02000002"));
        await merchants.Add(Merchant.Create("Pekara Mia", "02000003"));
        await merchants.Add(Merchant.Create("Jugopetrol pumpa", "02000004"));
        await merchants.Add(Merchant.Create("Kafić Sport", "02000005"));
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges();
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task A_kind_of_shop_finds_its_merchants()
    {
        await Refresh();

        var matches = await Search("pharmacy");

        Assert.Contains(matches, match => match.Merchant?.Name == "Apoteka BENU" && match.Score is not null);
    }

    [Fact]
    public async Task An_unmatched_merchant_is_found_by_meaning()
    {
        long purchase = await GivenUnmatched("MONTEFARM APOTEKA 12");
        await Refresh();

        var matches = await Search("pharmacy");

        Assert.Contains(matches, match => match.Merchant is null && match.PurchaseId == purchase);
    }

    [Fact]
    public async Task A_spelling_match_is_still_returned_before_the_sweep()
    {
        var matches = await Search("benu");

        Assert.Contains(matches, match => match.Merchant?.Name == "Apoteka BENU");
    }

    private async Task<long> GivenUnmatched(string merchantRaw)
    {
        using var scope = _services.CreateScope();
        var purchase = Purchase.Record(
            userId: 1,
            s_occurred.AddMinutes(Interlocked.Increment(ref s_sequence)),
            5.60m,
            [Expense.Record("Brufen 400mg", 5.60m)],
            merchantRaw: merchantRaw);
        await scope.ServiceProvider.GetRequiredService<IPurchaseRepository>().Add(purchase);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges();

        return purchase.Id;
    }

    private async Task Refresh()
    {
        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISearchIndex>().Refresh();
    }

    private async Task<IReadOnlyList<Expenses.Application.Dtos.MerchantMatchView>> Search(string term)
    {
        using var scope = _services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<MerchantService>().Search(term);
    }
}
