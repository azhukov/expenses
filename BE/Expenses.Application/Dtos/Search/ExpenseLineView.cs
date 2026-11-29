namespace Expenses.Application.Dtos;

/// <summary>
/// One expense line behind a chosen group, with what a spend answer needs from its purchase.
/// <see cref="Merchant"/> is the dictionary name, or the verbatim text where nothing was matched.
/// </summary>
public sealed record ExpenseLineView(
    long PurchaseId,
    DateTime OccurredAt,
    string? Merchant,
    string Description,
    decimal Amount,
    decimal Quantity,
    string? UnitCode,
    string? CategoryCode);
