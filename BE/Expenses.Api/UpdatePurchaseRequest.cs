namespace Expenses.Api;

/// <summary>
/// A revision of a recorded purchase, stated whole: what it would be recorded as, without a capture,
/// since a revision never changes the receipt (D1 of add-purchase-review-and-edit). An omitted
/// merchant leaves the purchase with none. <see cref="NotDuplicateOf"/> is as for recording (add-families D7).
/// </summary>
public sealed record UpdatePurchaseRequest(
    DateTime OccurredAt,
    decimal Amount,
    IReadOnlyList<ExpenseRequest> Expenses,
    MerchantRequest? Merchant = null,
    IReadOnlyList<long>? NotDuplicateOf = null);
