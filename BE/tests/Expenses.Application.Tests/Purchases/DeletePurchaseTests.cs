using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Services;
using Expenses.Application.Tests.Fakes;
using Expenses.Domain.Entities;
using ExtractionState = Expenses.Domain.Entities.Purchase.ExtractionState;

namespace Expenses.Application.Tests.Purchases;

/// <summary>
/// Scenarios from add-purchase-review-and-edit. purchase-recording: "A single purchase can be
/// deleted" ("Deleting a purchase", "Other purchases are untouched", "Reference data survives a
/// delete", "Deleting twice"); "The duplicate guard does not see a deleted purchase" ("Re-recording a
/// deleted purchase"). receipt-ingestion: "Deleting a purchase disposes of its receipt under the
/// sharing rule" ("An unshared receipt goes with its purchase", "A shared receipt is kept",
/// "Candidates go with the deleted purchase"); "A deleted purchase's invoice is no longer reported as
/// already recorded" ("Scanning a deleted invoice again"); "A person's review moves a purchase to
/// Reviewed" ("Marking reviewed without changes", "Marking reviewed twice", "Marking a purchase that
/// is not awaiting review").
/// </summary>
public sealed class DeletePurchaseTests
{
    private const string Ikof = "32AA324CFF5030271E16D59F7F8EF636";

    private const string Payload =
        "https://mapr.tax.gov.me/ic/#/verify?iic=" + Ikof + "&tin=02365928&crtd=2026-08-29T14:59:22+02:00&prc=8.48";

    private static readonly DateTime s_occurred = new(2026, 8, 19, 10, 15, 0, DateTimeKind.Unspecified);

    private readonly InMemoryLedger _ledger = new();

    public DeletePurchaseTests() => _ledger.Given(Unit.Create("PCS", "Piece", "pcs", Unit.UnitKind.Count));

    private PurchaseService Subject
        => new(_ledger, _ledger, _ledger, _ledger, new MerchantService(_ledger, _ledger), _ledger, _ledger, _ledger, _ledger, _ledger, _ledger.Reaches);

    private ReceiptService Receipts
        => new(_ledger, _ledger, _ledger, _ledger, _ledger, _ledger, _ledger, new ExtractionCascade([FakeStep.Silent("fiscal")]), _ledger, _ledger, _ledger.Reaches);

    // ---- Deleting -----------------------------------------------------------

    [Fact]
    public async Task Deleting_a_purchase()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        await Subject.Delete(purchase.Id);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Get(purchase.Id));
        Assert.Equal(ApplicationErrors.PurchaseNotFound, error.Error.Code);
        Assert.Empty(await Subject.List());
        Assert.Equal(0, await Subject.Count());
    }

    [Fact]
    public async Task Other_purchases_are_untouched()
    {
        var first = GivenPurchase(s_occurred, 1.00m);
        var second = GivenPurchase(s_occurred.AddDays(1), 2.00m);
        var third = GivenPurchase(s_occurred.AddDays(2), 3.00m);

        await Subject.Delete(second.Id);

        Assert.Equal([third.Id, first.Id], (await Subject.List()).Select(purchase => purchase.Id));
        Assert.Single((await Subject.Get(first.Id)).Expenses);
    }

    [Fact]
    public async Task Reference_data_survives_a_delete()
    {
        var recorded = await Subject.Record(
            s_occurred,
            2.50m,
            [new ExpenseCommand("JAJA", 2.50m, UnitCode: "PCS", UnitRaw: "kom")],
            new MerchantCommand("AROMA", "02440261"));

        await Subject.Delete(recorded.Purchase.Id);

        Assert.Contains(_ledger.UnitAliases, alias => alias.Alias == "kom");
        Assert.Single(_ledger.Merchants);
    }

    [Fact]
    public async Task Deleting_twice()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);
        var other = GivenPurchase(s_occurred.AddDays(1), 1.00m);
        await Subject.Delete(purchase.Id);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.Delete(purchase.Id));

        Assert.Equal(ApplicationErrors.PurchaseNotFound, error.Error.Code);
        Assert.Equal(other.Id, Assert.Single(await Subject.List()).Id);
    }

    [Fact]
    public async Task Re_recording_a_deleted_purchase()
    {
        var recorded = await Subject.Record(s_occurred, 23.40m, [new ExpenseCommand("Lunch", 23.40m, UnitCode: "PCS")]);
        await Subject.Delete(recorded.Purchase.Id);

        var again = await Subject.Record(s_occurred, 23.40m, [new ExpenseCommand("Lunch", 23.40m, UnitCode: "PCS")]);

        Assert.False(again.AlreadyRecorded);
    }

    // ---- What goes with it --------------------------------------------------

    [Fact]
    public async Task An_unshared_receipt_goes_with_its_purchase()
    {
        var file = _ledger.GivenReceiptFile(Jpeg(1));
        var purchase = GivenPurchase(s_occurred, 1.00m, file);

        await Subject.Delete(purchase.Id);

        Assert.False(_ledger.Files.ContainsKey(file.StorageKey));
    }

    [Fact]
    public async Task A_shared_receipt_is_kept()
    {
        var shared = _ledger.GivenReceiptFile(Jpeg(1));
        var deleted = GivenPurchase(s_occurred, 1.00m, shared);
        var kept = GivenPurchase(s_occurred.AddDays(1), 2.00m, shared);

        await Subject.Delete(deleted.Id);

        Assert.True(_ledger.Files.ContainsKey(shared.StorageKey));
        Assert.True((await Subject.Get(kept.Id)).HasReceiptImage);
        Assert.NotNull(await _ledger.Read(shared.StorageKey));
    }

    [Fact]
    public async Task A_file_that_cannot_be_removed_does_not_fail_the_delete()
    {
        var stuck = _ledger.GivenReceiptFile(Jpeg(1));
        var purchase = GivenPurchase(s_occurred, 1.00m, stuck);
        _ledger.UndeletableFiles.Add(stuck.StorageKey);

        await Subject.Delete(purchase.Id);

        Assert.Equal(0, await Subject.Count());
    }

    [Fact]
    public async Task Candidates_go_with_the_deleted_purchase()
    {
        var purchase = GivenPurchase(s_occurred, 8.48m, _ledger.GivenReceiptFile(Jpeg(1)));
        _ledger.Given(purchase.Id, Results.Reconciling("vision"));

        await Subject.Delete(purchase.Id);

        Assert.Null(await _ledger.FindLatest(purchase.Id));
    }

    [Fact]
    public async Task Scanning_a_deleted_invoice_again()
    {
        var invoice = FiscalInvoice.Create();
        invoice.SupplyIdentifiers(Ikof, jikr: null);
        var purchase = _ledger.Given(Purchase.Record(
            userId: 1,
            s_occurred,
            8.48m,
            [Expense.Record("Groceries", 8.48m)],
            fiscal: invoice,
            extraction: ExtractionState.Extracted));
        Assert.NotNull((await Receipts.CaptureFiscal(Payload)).AlreadyRecorded);

        await Subject.Delete(purchase.Id);

        Assert.Null((await Receipts.CaptureFiscal(Payload)).AlreadyRecorded);
    }

    // ---- Marking reviewed ---------------------------------------------------

    [Fact]
    public async Task Marking_reviewed_without_changes()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m, _ledger.GivenReceiptFile(Jpeg(1)), ExtractionState.NeedsReview);

        var reviewed = await Subject.MarkReviewed(purchase.Id);

        Assert.Equal(ExtractionState.Reviewed, reviewed.ExtractionState);
        Assert.Equal(ExtractionState.Reviewed, (await Subject.Get(purchase.Id)).ExtractionState);
        Assert.Equal(12.40m, reviewed.Amount);
    }

    [Fact]
    public async Task Marking_reviewed_twice()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m, _ledger.GivenReceiptFile(Jpeg(1)), ExtractionState.Reviewed);

        var reviewed = await Subject.MarkReviewed(purchase.Id);

        Assert.Equal(ExtractionState.Reviewed, reviewed.ExtractionState);
    }

    [Fact]
    public async Task Marking_a_purchase_that_is_not_awaiting_review()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m, _ledger.GivenReceiptFile(Jpeg(1)), ExtractionState.Extracted);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.MarkReviewed(purchase.Id));

        Assert.Equal(ApplicationErrors.PurchaseReviewNotAwaiting, error.Error.Code);
        Assert.Equal("Extracted", error.Error.Fields["extractionState"]);
    }

    [Fact]
    public async Task Marking_a_purchase_without_a_receipt()
    {
        var purchase = GivenPurchase(s_occurred, 12.40m);

        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.MarkReviewed(purchase.Id));

        Assert.Equal(ApplicationErrors.PurchaseReviewNotAwaiting, error.Error.Code);
        Assert.Null(error.Error.Fields["extractionState"]);
    }

    [Fact]
    public async Task Marking_a_purchase_that_does_not_exist()
    {
        var error = await Assert.ThrowsAsync<ExpensesException>(() => Subject.MarkReviewed(404));

        Assert.Equal(ApplicationErrors.PurchaseNotFound, error.Error.Code);
    }

    private Purchase GivenPurchase(
        DateTime occurredAt,
        decimal amount,
        StoredReceiptFile? receipt = null,
        ExtractionState? extraction = null)
        => _ledger.Given(Purchase.Record(
            userId: 1,
            occurredAt,
            amount,
            [Expense.Record("Groceries", amount)],
            receipt: receipt?.AsReceipt(),
            extraction: receipt is null ? null : extraction ?? ExtractionState.Extracted));

    private static byte[] Jpeg(byte seed) => [0xFF, 0xD8, 0xFF, seed, 0x01, 0x02];
}
