using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Services;
using Expenses.Application.Tests.Fakes;
using Expenses.Domain.Entities;

namespace Expenses.Application.Tests.Purchases;

/// <summary>
/// Scenarios from purchase-recording: "An invoice is recorded once per family", "An exact invoice code
/// comes from the fiscal code or the tax service", "A possible duplicate within the family needs an
/// answer", and the family half of "A revision may not duplicate another purchase" (add-families D5 to
/// D7). User 1 is <c>owner@example.com</c>; a friend is in the same family and an outsider is not.
/// </summary>
public sealed class FamilyDuplicateTests
{
    private const string Ikof = "32AA324CFF5030271E16D59F7F8EF636";

    private const string Payload =
        "https://mapr.tax.gov.me/ic/#/verify?iic=" + Ikof + "&tin=02365928&crtd=2026-08-29T14:59:22+02:00&prc=8.48";

    private static readonly DateTime s_at = new(2026, 8, 29, 14, 59, 22, DateTimeKind.Unspecified);

    private readonly InMemoryLedger _ledger = new();
    private readonly int _friend;
    private readonly int _partner;
    private readonly int _outsider;

    public FamilyDuplicateTests()
    {
        _ledger.Given(Unit.Create("PCS", "Piece", "pcs", Unit.UnitKind.Count));
        int family = _ledger.Given(Family.Create("Home")).Id;
        _friend = Member("friend@example.com", family);
        _partner = Member("partner@example.com", family);
        _outsider = _ledger.Given(User.Create("outsider@example.com")).Id;
        Owner.JoinFamily(family);
    }

    private User Owner => ((Interfaces.IUserRepository)_ledger).FindById(1).Result!;

    private PurchaseService Subject
        => new(_ledger, _ledger, _ledger, _ledger, new MerchantService(_ledger, _ledger), _ledger, _ledger, _ledger, _ledger, _ledger, _ledger.Reaches);

    [Fact]
    public async Task Two_members_scan_the_same_receipt()
    {
        long owners = (await Confirm(1, s_at, 8.48m)).Purchase.Id;
        var key = _ledger.GivenTemporaryCapture([0xFF, 0xD8, 0xFF, 0x01], ownerId: _friend);

        var refused = await Refused(ApplicationErrors.PurchaseInvoiceAlreadyRecorded, () => Confirm(_friend, s_at, 8.48m, key));

        Assert.Equal(owners, refused.Fields["purchaseId"]);
        Assert.Equal(s_at, refused.Fields["occurredAt"]);
        Assert.Equal(8.48m, refused.Fields["amount"]);
        Assert.Equal("owner@example.com", refused.Fields["recordedBy"]);
        Assert.Equal(false, refused.Fields["isMine"]);
        Assert.Contains("owner@example.com", refused.Message, StringComparison.Ordinal);
        Assert.Single(_ledger.Purchases);

        // Nothing was promoted: the capture is still there, and no file reached the permanent store.
        Assert.True(_ledger.HasTemporaryCapture(key));
        Assert.Empty(_ledger.Files);
    }

    [Fact]
    public async Task The_date_or_amount_was_changed()
    {
        long owners = (await Confirm(1, s_at, 8.48m)).Purchase.Id;
        await Subject.Update(owners, s_at.AddDays(2), 9.00m, Lines(9.00m));

        var refused = await Refused(ApplicationErrors.PurchaseInvoiceAlreadyRecorded, () => Confirm(_friend, s_at, 8.48m));

        Assert.Equal(owners, refused.Fields["purchaseId"]);
    }

    [Fact]
    public async Task Ones_own_receipt_without_a_family()
    {
        long first = (await Confirm(_outsider, s_at, 8.48m)).Purchase.Id;

        var refused = await Refused(ApplicationErrors.PurchaseInvoiceAlreadyRecorded, () => Confirm(_outsider, s_at, 8.50m));

        Assert.Equal(first, refused.Fields["purchaseId"]);
        Assert.Equal(true, refused.Fields["isMine"]);
    }

    [Fact]
    public async Task Someone_outside_the_family()
    {
        await Confirm(1, s_at, 8.48m);

        var recorded = await Confirm(_outsider, s_at, 8.48m);

        Assert.False(recorded.AlreadyRecorded);
        Assert.Equal(2, _ledger.Purchases.Count);
    }

    [Fact]
    public async Task The_earlier_purchase_is_deleted()
    {
        long owners = (await Confirm(1, s_at, 8.48m)).Purchase.Id;
        await Subject.Delete(owners);

        Assert.False((await Confirm(_friend, s_at, 8.48m)).AlreadyRecorded);
    }

    [Fact]
    public async Task A_repeated_confirmation_is_still_absorbed()
    {
        var first = await Confirm(1, s_at, 8.48m);
        var second = await Confirm(1, s_at, 8.48m);

        Assert.True(second.AlreadyRecorded);
        Assert.Equal(first.Purchase.Id, second.Purchase.Id);
    }

    [Fact]
    public async Task A_code_that_is_not_a_fiscal_one()
    {
        await Confirm(1, s_at, 8.48m, payload: "LOYALTY-0042");

        Assert.False((await Confirm(1, s_at.AddDays(1), 3.10m, payload: "LOYALTY-0042")).AlreadyRecorded);
        Assert.False((await Confirm(_friend, s_at.AddDays(2), 3.10m, payload: "LOYALTY-0042")).AlreadyRecorded);
        Assert.Equal(3, _ledger.Purchases.Count);
    }

    [Fact]
    public async Task Two_coffees_on_one_day()
    {
        var day = new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Unspecified);
        long owners = (await RecordAs(1, day, 2.90m)).Purchase.Id;

        var refused = await Refused(ApplicationErrors.PurchasePossibleDuplicate, () => RecordAs(_friend, day, 2.90m));

        Assert.Equal(owners, refused.Fields["purchaseId"]);
        Assert.Equal("owner@example.com", refused.Fields["recordedBy"]);
        Assert.Contains(owners.ToString(System.Globalization.CultureInfo.InvariantCulture), refused.Message, StringComparison.Ordinal);
        Assert.Contains("2026-12-26", refused.Message, StringComparison.Ordinal);
        Assert.Single(_ledger.Purchases);
    }

    [Fact]
    public async Task Saying_it_is_a_different_purchase()
    {
        long owners = (await RecordAs(1, s_at, 2.90m)).Purchase.Id;

        var recorded = await RecordAs(_friend, s_at, 2.90m, owners);

        Assert.False(recorded.AlreadyRecorded);
        Assert.Equal("friend@example.com", recorded.Purchase.RecordedBy);
    }

    [Fact]
    public async Task A_match_the_caller_was_not_shown()
    {
        long owners = (await RecordAs(1, s_at, 2.90m)).Purchase.Id;
        long partners = (await RecordAs(_partner, s_at, 2.90m, owners)).Purchase.Id;

        var refused = await Refused(ApplicationErrors.PurchasePossibleDuplicate, () => RecordAs(_friend, s_at, 2.90m, owners));

        Assert.Equal(partners, refused.Fields["purchaseId"]);
        Assert.False((await RecordAs(_friend, s_at, 2.90m, owners, partners)).AlreadyRecorded);
    }

    [Fact]
    public async Task An_invoice_already_recorded_cannot_be_waved_through()
    {
        long owners = (await Confirm(1, s_at, 8.48m)).Purchase.Id;

        await Refused(
            ApplicationErrors.PurchaseInvoiceAlreadyRecorded,
            () => Confirm(_friend, s_at, 8.48m, notDuplicateOf: [owners]));
    }

    [Fact]
    public async Task A_code_read_as_printed_text()
    {
        var invoice = FiscalInvoice.Create();
        invoice.RecordExtractedIdentifiers(Ikof, jikr: null, FiscalInvoice.FiscalSource.ReadAsText);
        long owners = _ledger.Given(Purchase.Record(
            1,
            s_at.AddDays(-1),
            1.00m,
            [Expense.Record("Bread", 1.00m)],
            fiscal: invoice,
            extraction: Purchase.ExtractionState.Extracted)).Id;

        var refused = await Refused(ApplicationErrors.PurchasePossibleDuplicate, () => Confirm(_friend, s_at, 8.48m));

        Assert.Equal(owners, refused.Fields["purchaseId"]);
        Assert.False((await Confirm(_friend, s_at, 8.48m, notDuplicateOf: [owners])).AlreadyRecorded);
    }

    [Fact]
    public async Task Matching_a_family_members_purchase()
    {
        long owners = (await RecordAs(1, s_at, 12.40m)).Purchase.Id;
        long friends = (await RecordAs(_friend, s_at.AddHours(1), 12.40m)).Purchase.Id;

        var refused = await Refused(
            ApplicationErrors.PurchasePossibleDuplicate,
            () => Subject.Update(friends, s_at, 12.40m, Lines(12.40m)));

        Assert.Equal(owners, refused.Fields["purchaseId"]);
        Assert.Equal(s_at.AddHours(1), _ledger.Purchases.Single(purchase => purchase.Id == friends).OccurredAt);

        var revised = await Subject.Update(friends, s_at, 12.40m, Lines(12.40m), notDuplicateOf: [owners]);
        Assert.Equal(s_at, revised.OccurredAt);
    }

    [Fact]
    public async Task Correcting_a_line_does_not_ask_again()
    {
        long owners = (await RecordAs(1, s_at, 12.40m)).Purchase.Id;
        long friends = (await RecordAs(_friend, s_at, 12.40m, owners)).Purchase.Id;

        var revised = await Subject.Update(friends, s_at, 12.40m, Lines(12.40m, "Dinner"));

        Assert.Equal("Dinner", Assert.Single(revised.Expenses).Description);
    }

    private int Member(string email, int family)
    {
        var user = _ledger.Given(User.Create(email));
        user.JoinFamily(family);
        return user.Id;
    }

    private Task<RecordPurchaseResult> RecordAs(int userId, DateTime at, decimal amount, params long[] notDuplicateOf)
    {
        _ledger.CurrentUserId = userId;
        return Subject.Record(at, amount, Lines(amount), notDuplicateOf: notDuplicateOf);
    }

    private Task<RecordPurchaseResult> Confirm(
        int userId,
        DateTime at,
        decimal amount,
        Guid? key = null,
        string payload = Payload,
        long[]? notDuplicateOf = null)
    {
        _ledger.CurrentUserId = userId;
        return Subject.Record(
            at,
            amount,
            Lines(amount),
            capture: new CapturedReceiptCommand(
                key,
                Purchase.ExtractionState.Extracted,
                FiscalSource: FiscalInvoice.FiscalSource.RetrievedFromService,
                FiscalPayload: payload),
            notDuplicateOf: notDuplicateOf);
    }

    private static ExpenseCommand[] Lines(decimal amount, string description = "Line")
        => [new(description, amount, UnitCode: "PCS")];

    private static async Task<ApplicationError> Refused(string code, Func<Task> attempt)
    {
        var error = (await Assert.ThrowsAsync<ExpensesException>(attempt)).Error;
        Assert.Equal(code, error.Code);
        return error;
    }
}
