using Expenses.Domain.Entities;
using Expenses.Application.Dtos;

namespace Expenses.Api;

/// <summary>
/// A recorded purchase, with <see cref="AlreadyRecorded"/> beside the status code so a client that
/// only reads the body can still tell the two outcomes apart (D3).
/// </summary>
public sealed record RecordPurchaseResponse(
    long Id,
    DateTime OccurredAt,
    decimal Amount,
    long? MerchantId,
    string? MerchantRaw,
    bool HasReceiptImage,
    IReadOnlyList<ExpenseView> Expenses,
    decimal TotalSaving,
    decimal? SavingPercentage,
    bool AlreadyRecorded,
    MerchantView? Merchant,
    bool MerchantNewlyAdded)
{
    /// <summary>The address of the user who recorded it, and whether that is the caller (add-families D3).</summary>
    public required string RecordedBy { get; init; }

    public required bool IsMine { get; init; }

    public string? AlsoRecordedBy { get; init; }

    /// <summary>The fiscal invoice the purchase was recorded against, apart from its image (D41).</summary>
    public FiscalInvoiceView? Fiscal { get; init; }

    public Purchase.ExtractionState? ExtractionState { get; init; }

    /// <summary>Values extraction read that were not kept, and why. Empty unless a capture was confirmed.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public static RecordPurchaseResponse Of(RecordPurchaseResult result) => new(
        result.Purchase.Id,
        result.Purchase.OccurredAt,
        result.Purchase.Amount,
        result.Purchase.MerchantId,
        result.Purchase.MerchantRaw,
        result.Purchase.HasReceiptImage,
        result.Purchase.Expenses,
        result.Purchase.TotalSaving,
        result.Purchase.SavingPercentage,
        result.AlreadyRecorded,
        result.Merchant,
        result.MerchantNewlyAdded)
    {
        RecordedBy = result.Purchase.RecordedBy,
        IsMine = result.Purchase.IsMine,
        AlsoRecordedBy = result.Purchase.AlsoRecordedBy,
        Fiscal = result.Purchase.Fiscal,
        ExtractionState = result.Purchase.ExtractionState,
        Warnings = result.Warnings,
    };
}
