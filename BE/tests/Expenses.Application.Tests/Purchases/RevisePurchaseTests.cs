using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Services;
using Expenses.Application.Tests.Fakes;
using Expenses.Domain.Entities;
using ExtractionState = Expenses.Domain.Entities.Purchase.ExtractionState;

namespace Expenses.Application.Tests.Purchases;

/// <summary>
/// Scenarios from add-purchase-review-and-edit. purchase-recording: "A purchase can be revised as a
/// whole" ("Revising lines and amount together", "A revision that does not reconcile changes
/// nothing", "Revising the occurrence", "Revising the merchant", "Omitting the merchant removes it",
/// "Receipt and fiscal identity survive a revision", "A fiscal-backed amount can be revised",
/// "Revising a purchase that does not exist", "Repeating a revision"); "A revision may not duplicate
/// another purchase" ("A revision collides with another purchase", "Keeping its own occurrence and
/// amount"). receipt-ingestion: "Revising a purchase that needs review".
/// </summary>
public sealed class RevisePurchaseTests
{
    private static readonly DateTime s_occurred = new(2026, 8, 19, 14, 3, 0, DateTimeKind.Unspecified);

    private readonly InMemoryLedger _ledger = new();

    public RevisePurchaseTests() => _ledger.Given(Unit.Create("PCS", "Piece", "pcs", Unit.UnitKind.Count));

    private PurchaseService Subject
        => new(_ledger, _ledger, _ledger, _ledger, new MerchantService(_ledger, _ledger), _ledger, _ledger, _ledger, _ledger, _ledger, _ledger.Reaches);

    private static ExpenseCommand Line(string description, decimal amount)
        => new(description, amount, Quantity: 1m, UnitCode: "PCS");

    [Fact]
    public async Task Revising_lines_and_amount_together()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        var revised = await Subject.Update(
            purchase.Id,
            s_occurred,
            13.10m,
            [Line("Bread", 10.00m), Line("Milk", 3.10m)]);

        Assert.Equal(purchase.Id, revised.Id);
        var read = await Subject.Get(purchase.Id);
        Assert.Equal(13.10m, read.Amount);
        Assert.Equal(["Bread", "Milk"], read.Expenses.Select(expense => expense.Description));
    }

    [Fact]
    public async Task A_revision_that_does_not_reconcile_changes_nothing()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Update(
            purchase.Id,
            s_occurred,
            13.10m,
            [Line("Bread", 12.40m)]));

        Assert.Equal(ApplicationErrors.PurchaseReconciliationMismatch, error.Error.Code);
        var read = await Subject.Get(purchase.Id);
        Assert.Equal(12.40m, read.Amount);
        Assert.Equal("Groceries", Assert.Single(read.Expenses).Description);
    }

    [Fact]
    public async Task A_revision_with_no_lines_is_refused()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Update(purchase.Id, s_occurred, 0m, []));

        Assert.Equal(ApplicationErrors.PurchaseNoExpenses, error.Error.Code);
    }

    [Fact]
    public async Task Revising_the_occurrence()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        await Subject.Update(purchase.Id, new DateTime(2026, 8, 18), 12.40m, [Line("Groceries", 12.40m)]);

        Assert.Equal(new DateTime(2026, 8, 18, 0, 0, 0), (await Subject.Get(purchase.Id)).OccurredAt);
    }

    [Fact]
    public async Task Revising_the_merchant()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        var revised = await Subject.Update(
            purchase.Id,
            s_occurred,
            12.40m,
            [Line("Groceries", 12.40m)],
            new MerchantCommand("IDEA", "02440261"));

        var merchant = Assert.Single(_ledger.Merchants);
        Assert.Equal(merchant.Id, revised.MerchantId);
        Assert.Equal("IDEA", revised.MerchantRaw);
    }

    [Fact]
    public async Task Omitting_the_merchant_removes_it()
    {
        var merchant = _ledger.Given(Merchant.Create("AROMA", "02440261"));
        var purchase = _ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            12.40m,
            [Expense.Record("Groceries", 12.40m)],
            merchant.Id,
            "AROMA"));

        var revised = await Subject.Update(purchase.Id, s_occurred, 12.40m, [Line("Groceries", 12.40m)]);

        Assert.Null(revised.MerchantId);
        Assert.Null(revised.MerchantRaw);
    }

    [Fact]
    public async Task Receipt_and_fiscal_identity_survive_a_revision()
    {
        var file = _ledger.GivenReceiptFile([0xFF, 0xD8, 0xFF, 0x01]);
        var purchase = GivenPurchase(s_occurred, 12.40m, file.AsReceipt(), ExtractionState.Extracted);

        var revised = await Subject.Update(purchase.Id, s_occurred, 12.40m, [Line("Groceries", 12.40m)]);

        Assert.True(revised.HasReceiptImage);
        Assert.Equal(file.StorageKey, _ledger.Purchases.Single().Receipt!.StorageKey);
        Assert.Equal(ExtractionState.Extracted, revised.ExtractionState);
    }

    [Fact]
    public async Task A_fiscal_backed_amount_can_be_revised()
    {
        var file = _ledger.GivenReceiptFile([0xFF, 0xD8, 0xFF, 0x02]);
        var purchase = GivenPurchase(s_occurred, 25.00m, file.AsReceipt(), ExtractionState.Extracted);

        var revised = await Subject.Update(purchase.Id, s_occurred, 24.50m, [Line("Groceries", 24.50m)]);

        Assert.Equal(24.50m, revised.Amount);
    }

    [Fact]
    public async Task Revising_a_purchase_that_needs_review()
    {
        var file = _ledger.GivenReceiptFile([0xFF, 0xD8, 0xFF, 0x03]);
        var purchase = GivenPurchase(s_occurred, 12.40m, file.AsReceipt(), ExtractionState.NeedsReview);

        var revised = await Subject.Update(purchase.Id, s_occurred, 12.40m, [Line("Groceries", 12.40m)]);

        Assert.Equal(ExtractionState.Reviewed, revised.ExtractionState);
    }

    [Fact]
    public async Task Revising_a_purchase_that_does_not_exist()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Update(
            404,
            s_occurred,
            12.40m,
            [Line("Groceries", 12.40m)]));

        Assert.Equal(ApplicationErrors.PurchaseNotFound, error.Error.Code);
    }

    [Fact]
    public async Task Repeating_a_revision()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        await Subject.Update(purchase.Id, s_occurred, 13.10m, [Line("Bread", 13.10m)]);
        var again = await Subject.Update(purchase.Id, s_occurred, 13.10m, [Line("Bread", 13.10m)]);

        Assert.Equal(13.10m, again.Amount);
        Assert.Equal("Bread", Assert.Single(again.Expenses).Description);
        Assert.Single(_ledger.Purchases);
    }

    [Fact]
    public async Task A_revision_collides_with_another_purchase()
    {
        var a = GivenPurchase(s_occurred, 12.40m);
        var b = GivenPurchase(s_occurred.AddHours(1), 12.40m);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Update(
            b.Id,
            s_occurred,
            12.40m,
            [Line("Groceries", 12.40m)]));

        Assert.Equal(ApplicationErrors.PurchaseOccurrenceConflict, error.Error.Code);
        Assert.Equal(a.Id, error.Error.Fields["conflictingPurchaseId"]);
        Assert.Equal(s_occurred.AddHours(1), (await Subject.Get(b.Id)).OccurredAt);
    }

    [Fact]
    public async Task A_revision_that_loses_the_race_at_save_names_the_winner()
    {
        var b = GivenPurchase(s_occurred.AddHours(1), 12.40m);
        _ledger.ConcurrentWinner = Purchase.Record(userId: 1, s_occurred, 12.40m, [Expense.Record("Groceries", 12.40m)]);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Update(
            b.Id,
            s_occurred,
            12.40m,
            [Line("Groceries", 12.40m)]));

        Assert.Equal(ApplicationErrors.PurchaseOccurrenceConflict, error.Error.Code);
        var winner = _ledger.Purchases.Single(purchase => purchase.Id != b.Id);
        Assert.Equal(winner.Id, error.Error.Fields["conflictingPurchaseId"]);
    }

    [Fact]
    public async Task Keeping_its_own_occurrence_and_amount()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        var revised = await Subject.Update(
            purchase.Id,
            s_occurred,
            12.40m,
            [Line("Bread", 10.00m), Line("Milk", 2.40m)]);

        Assert.Equal(2, revised.Expenses.Count);
    }

    private Purchase GivenPurchase(
        DateTime occurredAt,
        decimal amount,
        Receipt? receipt = null,
        ExtractionState? extraction = null)
        => _ledger.Given(Purchase.Record(
            userId: 1,
            occurredAt,
            amount,
            [Expense.Record("Groceries", amount)],
            receipt: receipt,
            extraction: extraction));
}
