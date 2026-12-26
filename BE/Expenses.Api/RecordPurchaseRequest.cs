namespace Expenses.Api;

/// <summary>
/// <see cref="OccurredAt"/> may be omitted only when <see cref="Capture"/> is supplied and its
/// fiscal QR decoded an invoice creation timestamp (D5). <see cref="NotDuplicateOf"/> names the family's
/// purchases the caller says this one is not, after being asked about each (add-families D7).
/// </summary>
public sealed record RecordPurchaseRequest(
    decimal Amount,
    IReadOnlyList<ExpenseRequest> Expenses,
    MerchantRequest? Merchant = null,
    DateTime? OccurredAt = null,
    CapturedReceiptRequest? Capture = null,
    IReadOnlyList<long>? NotDuplicateOf = null);
