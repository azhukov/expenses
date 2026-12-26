namespace Expenses.Application.Dtos;

/// <summary>
/// The purchase of the caller's family that a capture's invoice appears to be recorded against already.
/// Where <see cref="PreventsConfirmation"/> is set the invoice codes are exact and confirming the
/// capture is refused; otherwise it is a warning the reviewer may confirm through (D39, add-families D5).
/// </summary>
public sealed record AlreadyRecordedInvoice(
    long PurchaseId,
    DateTime OccurredAt,
    decimal Amount,
    string RecordedBy,
    bool IsMine,
    bool PreventsConfirmation);
