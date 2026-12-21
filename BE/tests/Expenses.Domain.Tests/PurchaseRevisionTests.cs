using Expenses.Domain.Entities;
using ExtractionState = Expenses.Domain.Entities.Purchase.ExtractionState;
using FiscalSource = Expenses.Domain.Entities.FiscalInvoice.FiscalSource;

namespace Expenses.Domain.Tests;

/// <summary>
/// Scenarios from purchase-recording, "A purchase can be revised as a whole", and from
/// receipt-ingestion, "A person's review moves a purchase to Reviewed" (add-purchase-review-and-edit).
/// </summary>
public sealed class PurchaseRevisionTests
{
    private const string Payload =
        "https://mapr.tax.gov.me/ic/#/verify?iic=32AA324CFF5030271E16D59F7F8EF636"
        + "&tin=02365928&crtd=2026-08-29T14:59:22+02:00&prc=12.40";

    private static readonly DateTime s_occurred = new(2026, 8, 19, 14, 3, 0, DateTimeKind.Unspecified);

    private static Purchase Manual(decimal amount = 12.40m, long? merchantId = null, string? merchantRaw = null)
        => Purchase.Record(
            userId: 1,
            s_occurred,
            amount,
            [Expense.Record("Lunch", amount: amount)],
            merchantId,
            merchantRaw);

    private static Purchase Read(ExtractionState state)
    {
        var invoice = FiscalInvoice.Create();
        invoice.RecordPayload(Payload, FiscalSource.SuppliedAtUpload);

        return Purchase.Record(
            userId: 1,
            s_occurred,
            amount: 12.40m,
            [Expense.Record("Lunch", amount: 12.40m)],
            receipt: Receipt.Of("ab/cd/abcd.jpg", "image/jpeg", sizeInBytes: 2_000),
            fiscal: invoice,
            extraction: state,
            extractionFailureReason: state == ExtractionState.Failed ? "unreadable" : null);
    }

    [Fact]
    public void Revising_lines_and_amount_together()
    {
        var purchase = Manual();

        purchase.Revise(
            s_occurred,
            13.10m,
            [Expense.Record("Bread", amount: 10.00m), Expense.Record("Milk", amount: 3.10m)]);

        Assert.Equal(13.10m, purchase.Amount);
        Assert.Equal(["Bread", "Milk"], purchase.Expenses.Select(expense => expense.Description));
    }

    [Fact]
    public void A_revision_that_does_not_reconcile_changes_nothing()
    {
        var purchase = Manual(merchantRaw: "IDEA");

        Assert.Throws<InvalidOperationException>(() => purchase.Revise(
            s_occurred.AddDays(-1),
            13.10m,
            [Expense.Record("Bread", amount: 12.40m)],
            merchantRaw: "VOLI"));

        Assert.Equal(12.40m, purchase.Amount);
        Assert.Equal(s_occurred, purchase.OccurredAt);
        Assert.Equal("IDEA", purchase.MerchantRaw);
        Assert.Equal("Lunch", Assert.Single(purchase.Expenses).Description);
    }

    [Fact]
    public void A_revision_with_no_lines_changes_nothing()
    {
        var purchase = Manual();

        Assert.Throws<InvalidOperationException>(() => purchase.Revise(s_occurred, 0m, []));

        Assert.Single(purchase.Expenses);
    }

    [Fact]
    public void A_negative_amount_is_refused()
    {
        var purchase = Manual();

        Assert.Throws<ArgumentOutOfRangeException>(() => purchase.Revise(
            s_occurred,
            -1m,
            [Expense.Record("Lunch", amount: 12.40m)]));

        Assert.Equal(12.40m, purchase.Amount);
    }

    [Fact]
    public void Revising_the_occurrence_keeps_the_wall_clock_value()
    {
        var purchase = Manual();
        var utc = new DateTime(2026, 8, 18, 0, 0, 0, DateTimeKind.Utc);

        purchase.Revise(utc, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]);

        Assert.Equal(new DateTime(2026, 8, 18, 0, 0, 0), purchase.OccurredAt);
        Assert.Equal(DateTimeKind.Unspecified, purchase.OccurredAt.Kind);
    }

    [Fact]
    public void Revising_the_merchant()
    {
        var purchase = Manual();

        purchase.Revise(s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)], merchantId: 7, merchantRaw: "IDEA");

        Assert.Equal(7, purchase.MerchantId);
        Assert.Equal("IDEA", purchase.MerchantRaw);
    }

    [Fact]
    public void Omitting_the_merchant_removes_it()
    {
        var purchase = Manual(merchantId: 7, merchantRaw: "IDEA");

        purchase.Revise(s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]);

        Assert.Null(purchase.MerchantId);
        Assert.Null(purchase.MerchantRaw);
    }

    [Fact]
    public void Receipt_and_fiscal_identity_survive_a_revision()
    {
        var purchase = Read(ExtractionState.Extracted);
        var receipt = purchase.Receipt;
        var fiscal = purchase.Fiscal;

        purchase.Revise(s_occurred, 24.50m, [Expense.Record("Lunch", amount: 24.50m)]);

        Assert.Same(receipt, purchase.Receipt);
        Assert.Same(fiscal, purchase.Fiscal);
    }

    [Fact]
    public void Revising_a_purchase_that_needs_review()
    {
        var purchase = Read(ExtractionState.NeedsReview);

        purchase.Revise(s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]);

        Assert.Equal(ExtractionState.Reviewed, purchase.Extraction);
    }

    [Theory]
    [InlineData(ExtractionState.Extracted)]
    [InlineData(ExtractionState.Failed)]
    [InlineData(ExtractionState.Reviewed)]
    public void Revising_a_purchase_in_any_other_state_keeps_it(ExtractionState state)
    {
        var purchase = Read(state);

        purchase.Revise(s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]);

        Assert.Equal(state, purchase.Extraction);
    }

    [Fact]
    public void Revising_a_purchase_without_a_receipt()
    {
        var purchase = Manual();

        purchase.Revise(s_occurred, 12.40m, [Expense.Record("Lunch", amount: 12.40m)]);

        Assert.Null(purchase.Extraction);
    }

    [Fact]
    public void A_rejected_revision_leaves_needs_review_in_place()
    {
        var purchase = Read(ExtractionState.NeedsReview);

        Assert.Throws<InvalidOperationException>(() => purchase.Revise(
            s_occurred,
            13.10m,
            [Expense.Record("Lunch", amount: 12.40m)]));

        Assert.Equal(ExtractionState.NeedsReview, purchase.Extraction);
    }

    [Fact]
    public void Marking_reviewed_without_changes()
    {
        var purchase = Read(ExtractionState.NeedsReview);

        purchase.MarkReviewed();

        Assert.Equal(ExtractionState.Reviewed, purchase.Extraction);
        Assert.Equal(12.40m, purchase.Amount);
        Assert.Equal(s_occurred, purchase.OccurredAt);
        Assert.Equal("Lunch", Assert.Single(purchase.Expenses).Description);
    }

    [Fact]
    public void Marking_reviewed_twice()
    {
        var purchase = Read(ExtractionState.Reviewed);

        purchase.MarkReviewed();

        Assert.Equal(ExtractionState.Reviewed, purchase.Extraction);
    }

    [Theory]
    [InlineData(ExtractionState.Extracted)]
    [InlineData(ExtractionState.Failed)]
    public void Marking_a_purchase_that_is_not_awaiting_review(ExtractionState state)
    {
        var purchase = Read(state);

        var refused = Assert.Throws<InvalidOperationException>(purchase.MarkReviewed);

        Assert.Contains(state.ToString(), refused.Message, StringComparison.Ordinal);
        Assert.Equal(state, purchase.Extraction);
    }

    [Fact]
    public void Marking_a_purchase_without_a_receipt_is_refused()
    {
        var purchase = Manual();

        Assert.Throws<InvalidOperationException>(purchase.MarkReviewed);
        Assert.Null(purchase.Extraction);
    }
}
