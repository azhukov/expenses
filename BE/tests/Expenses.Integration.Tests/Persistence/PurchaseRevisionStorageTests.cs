using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Domain.Entities;
using Expenses.Infrastructure;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ExtractionState = Expenses.Domain.Entities.Purchase.ExtractionState;

namespace Expenses.Integration.Tests.Persistence;

/// <summary>
/// The storage side of add-purchase-review-and-edit, over real PostgreSQL. purchase-recording: "A
/// purchase can be revised as a whole" ("Revising lines and amount together"), "A revision may not
/// duplicate another purchase" (the unique index deciding at save), "A single purchase can be
/// deleted" ("Deleting a purchase", "Reference data survives a delete"), "The duplicate guard does
/// not see a deleted purchase", "Listings can be limited to purchases needing review".
/// receipt-ingestion: "A deleted purchase's invoice is no longer reported as already recorded", and
/// Reviewed as a stored extraction state.
///
/// Each test runs against a database of its own, so a delete cannot reach what another class arranged.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PurchaseRevisionStorageTests(PostgresFixture postgres)
{
    private const string Ikof = "32AA324CFF5030271E16D59F7F8EF636";

    private static readonly DateTime s_occurred = new(2026, 8, 19, 14, 3, 0, DateTimeKind.Unspecified);

    [Fact]
    public async Task A_revision_persists_every_field_and_replaces_the_lines()
    {
        await using var ledger = await Ledger.Start(postgres, "revise_persist");
        var merchant = await ledger.GivenMerchant(Merchant.Create("AROMA", "02440261"));
        var purchase = await ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            12.40m,
            [Expense.Record("Lunch", 12.40m, quantity: 1m, unitId: 1)],
            merchant.Id,
            "AROMA"));

        using (var scope = ledger.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<PurchaseService>().Update(
                purchase.Id,
                new DateTime(2026, 8, 18),
                13.10m,
                [
                    new ExpenseCommand("Bread", 10.00m, Quantity: 1m, UnitCode: "PCS"),
                    new ExpenseCommand("Milk", 3.10m, Quantity: 1m, UnitCode: "PCS"),
                ]);
        }

        await using var context = ledger.Context();
        var stored = await context.Purchases.Include(read => read.Expenses).SingleAsync();
        Assert.Equal(new DateTime(2026, 8, 18), stored.OccurredAt);
        Assert.Equal(13.10m, stored.Amount);
        Assert.Null(stored.MerchantId);
        Assert.Null(stored.MerchantRaw);
        Assert.Equal(["Bread", "Milk"], stored.Expenses.Select(expense => expense.Description).Order());
        Assert.Equal(2, await ledger.Rows("expenses"));
        Assert.Equal(1, await ledger.Rows("merchants"));
    }

    [Fact]
    public async Task The_unique_index_refuses_a_revision_onto_another_purchase()
    {
        await using var ledger = await Ledger.Start(postgres, "revise_index");
        await ledger.Given(Purchase.Record(userId: 1, s_occurred, 12.40m, [Expense.Record("A", 12.40m)]));
        var other = await ledger.Given(Purchase.Record(userId: 1, s_occurred.AddHours(1), 12.40m, [Expense.Record("B", 12.40m)]));

        using (var scope = ledger.Services.CreateScope())
        {
            var loaded = await scope.ServiceProvider.GetRequiredService<IPurchaseRepository>().FindById(TestUsers.First, other.Id);
            loaded!.Revise(s_occurred, 12.40m, [Expense.Record("B", 12.40m)]);

            await Assert.ThrowsAsync<DuplicatePurchaseException>(
                () => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges());
        }

        await using var context = ledger.Context();
        Assert.Equal(s_occurred.AddHours(1), (await context.Purchases.SingleAsync(read => read.Id == other.Id)).OccurredAt);
    }

    [Fact]
    public async Task A_revision_that_collides_names_the_other_purchase()
    {
        await using var ledger = await Ledger.Start(postgres, "revise_conflict");
        var first = await ledger.Given(Purchase.Record(userId: 1, s_occurred, 12.40m, [Expense.Record("A", 12.40m)]));
        var second = await ledger.Given(Purchase.Record(userId: 1, s_occurred.AddHours(1), 12.40m, [Expense.Record("B", 12.40m)]));

        using var scope = ledger.Services.CreateScope();
        var error = await Assert.ThrowsAsync<ExpensesException>(() => scope.ServiceProvider.GetRequiredService<PurchaseService>()
            .Update(second.Id, s_occurred, 12.40m, [new ExpenseCommand("B", 12.40m, Quantity: 1m, UnitCode: "PCS")]));

        Assert.Equal(ApplicationErrors.PurchaseOccurrenceConflict, error.Error.Code);
        Assert.Equal(first.Id, error.Error.Fields["conflictingPurchaseId"]);
    }

    [Fact]
    public async Task Keeping_its_own_occurrence_and_amount_is_not_a_collision()
    {
        await using var ledger = await Ledger.Start(postgres, "revise_self");
        var purchase = await ledger.Given(Purchase.Record(userId: 1, s_occurred, 12.40m, [Expense.Record("A", 12.40m)]));

        using var scope = ledger.Services.CreateScope();
        var revised = await scope.ServiceProvider.GetRequiredService<PurchaseService>().Update(
            purchase.Id,
            s_occurred,
            12.40m,
            [new ExpenseCommand("A", 10.00m, Quantity: 1m, UnitCode: "PCS"), new ExpenseCommand("B", 2.40m, Quantity: 1m, UnitCode: "PCS")]);

        Assert.Equal(2, revised.Expenses.Count);
    }

    [Fact]
    public async Task Deleting_removes_the_purchase_and_its_lines_and_keeps_reference_data()
    {
        await using var ledger = await Ledger.Start(postgres, "delete_one");
        var merchant = await ledger.GivenMerchant(Merchant.Create("AROMA", "02440261"));
        var deleted = await ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            3.00m,
            [Expense.Record("A", 1.00m), Expense.Record("B", 2.00m)],
            merchant.Id,
            "AROMA"));
        var kept = await ledger.Given(Purchase.Record(userId: 1, s_occurred.AddDays(1), 4.00m, [Expense.Record("C", 4.00m)]));
        long categories = await ledger.Rows("categories");
        long units = await ledger.Rows("units");

        using (var scope = ledger.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<PurchaseService>().Delete(deleted.Id);
        }

        Assert.Equal(1, await ledger.Rows("purchases"));
        Assert.Equal(1, await ledger.Rows("expenses"));
        Assert.Equal(1, await ledger.Rows("merchants"));
        Assert.Equal(categories, await ledger.Rows("categories"));
        Assert.Equal(units, await ledger.Rows("units"));
        await using var context = ledger.Context();
        Assert.Equal(kept.Id, (await context.Purchases.SingleAsync()).Id);
    }

    [Fact]
    public async Task The_duplicate_guard_and_the_invoice_lookup_no_longer_see_a_deleted_purchase()
    {
        await using var ledger = await Ledger.Start(postgres, "delete_guard");
        var invoice = FiscalInvoice.Create();
        invoice.SupplyIdentifiers(Ikof, jikr: null);
        var deleted = await ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            23.40m,
            [Expense.Record("Lunch", 23.40m)],
            fiscal: invoice,
            extraction: ExtractionState.Extracted));

        using (var scope = ledger.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<PurchaseService>().Delete(deleted.Id);
        }

        using var after = ledger.Services.CreateScope();
        Assert.Empty(await after.ServiceProvider.GetRequiredService<IPurchaseRepository>().ListInvoiceCarriers(Reaching.Only(TestUsers.First), [Ikof]));
        var again = await after.ServiceProvider.GetRequiredService<PurchaseService>()
            .Record(s_occurred, 23.40m, [new ExpenseCommand("Lunch", 23.40m, Quantity: 1m, UnitCode: "PCS")]);
        Assert.False(again.AlreadyRecorded);
    }

    [Fact]
    public async Task Listing_by_state_spans_every_date_unless_bounded()
    {
        await using var ledger = await Ledger.Start(postgres, "list_state");
        var lastYear = await ledger.Given(Read(s_occurred.AddYears(-1), 1.00m, ExtractionState.NeedsReview, "aa/1"));
        var recent = await ledger.Given(Read(s_occurred, 2.00m, ExtractionState.NeedsReview, "aa/2"));
        await ledger.Given(Read(s_occurred.AddDays(1), 3.00m, ExtractionState.Extracted, "aa/3"));
        await ledger.Given(Purchase.Record(userId: 1, s_occurred.AddDays(2), 4.00m, [Expense.Record("D", 4.00m)]));

        using var scope = ledger.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPurchaseRepository>();
        var unbounded = await repository.List(Reaching.Only(TestUsers.First), new PurchaseListQuery(null, null, 0, 50, ExtractionState.NeedsReview));
        var bounded = await repository.List(Reaching.Only(TestUsers.First), new PurchaseListQuery(
            DateOnly.FromDateTime(s_occurred).AddDays(-1),
            null,
            0,
            50,
            ExtractionState.NeedsReview));

        Assert.Equal([recent.Id, lastYear.Id], unbounded.Select(purchase => purchase.Id));
        Assert.Equal(recent.Id, Assert.Single(bounded).Id);
    }

    [Fact]
    public async Task Reviewed_is_stored_and_read_back()
    {
        await using var ledger = await Ledger.Start(postgres, "reviewed_state");
        var purchase = await ledger.Given(Read(s_occurred, 2.00m, ExtractionState.NeedsReview, "bb/1"));

        using (var scope = ledger.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<PurchaseService>().MarkReviewed(purchase.Id);
        }

        await using var context = ledger.Context();
        Assert.Equal(ExtractionState.Reviewed, (await context.Purchases.SingleAsync()).Extraction);
        Assert.Equal(5, await context.Database.SqlQueryRaw<int>("select receipt_state as \"Value\" from purchases").SingleAsync());
    }

    private static Purchase Read(DateTime occurredAt, decimal amount, ExtractionState state, string storageKey)
        => Purchase.Record(
            userId: 1,
            occurredAt,
            amount,
            [Expense.Record("Line", amount)],
            receipt: new StoredReceiptFile(storageKey, "image/jpeg", 10).AsReceipt(),
            extraction: state);

    private sealed class Ledger(ServiceProvider services, string connectionString) : IAsyncDisposable
    {
        public ServiceProvider Services { get; } = services;

        public static async Task<Ledger> Start(PostgresFixture postgres, string database)
        {
            string connectionString = await postgres.ProvisionAnother(database);

            var services = new ServiceCollection()
                .AddLogging()
                .AddExpensesInfrastructure(new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        [$"ConnectionStrings:{ExpensesInfrastructure.ConnectionName}"] = connectionString,
                    })
                    .Build())
                .AddSingleton<ICurrentUser>(new FixedCurrentUser(TestUsers.First))
                .BuildServiceProvider();

            await services.PrepareExpensesDatabase(applyMigrations: true);

            return new Ledger(services, connectionString);
        }

        public ExpensesDbContext Context()
            => new(new DbContextOptionsBuilder<ExpensesDbContext>().UseNpgsql(connectionString).Options);

        public async Task<Purchase> Given(Purchase purchase)
        {
            using var scope = Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IPurchaseRepository>().Add(purchase);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges();

            return purchase;
        }

        public async Task<Merchant> GivenMerchant(Merchant merchant)
        {
            using var scope = Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IMerchantRepository>().Add(merchant);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges();

            return merchant;
        }

        /// <summary>Counted in SQL, so nothing the change tracker remembers can stand in for a row.</summary>
        public async Task<long> Rows(string table)
        {
            string sql = table switch
            {
                "purchases" => "select count(*) as \"Value\" from purchases",
                "expenses" => "select count(*) as \"Value\" from expenses",
                "merchants" => "select count(*) as \"Value\" from merchants",
                "categories" => "select count(*) as \"Value\" from categories",
                "units" => "select count(*) as \"Value\" from units",
                _ => throw new ArgumentOutOfRangeException(nameof(table), table, "Not a table these tests count."),
            };

            await using var context = Context();

            return await context.Database.SqlQueryRaw<long>(sql).SingleAsync();
        }

        public ValueTask DisposeAsync() => Services.DisposeAsync();
    }
}
