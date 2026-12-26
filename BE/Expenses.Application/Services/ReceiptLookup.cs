using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

internal static class ReceiptLookup
{
    /// <summary>
    /// The caller's own purchase, to be changed. A family member's is refused as theirs, since the
    /// caller can read it and "not found" would contradict that (add-families D4).
    /// </summary>
    public static async Task<Purchase> Require(
        this IPurchaseRepository purchases,
        LedgerReaches reaches,
        long purchaseId,
        CancellationToken cancellationToken)
    {
        if (await purchases.FindById(reaches.Mine.CallerId, purchaseId, cancellationToken) is { } owned)
        {
            return owned;
        }

        var family = await reaches.Family(cancellationToken);
        var theirs = await purchases.RequireWithin(family, purchaseId, cancellationToken);

        throw ExpensesException.For(
            ApplicationErrors.PurchaseNotOwner,
            $"Purchase {purchaseId} was recorded by {family.RecordedBy(theirs)}, and only they may change it.",
            ("id", purchaseId),
            ("recordedBy", family.RecordedBy(theirs)));
    }

    /// <summary>
    /// A purchase within reach, or not found: one outside it is answered exactly as one that does not
    /// exist, so the answer never confirms that an identifier is in use (add-users D6).
    /// </summary>
    public static async Task<Purchase> RequireWithin(
        this IPurchaseRepository purchases,
        LedgerReach reach,
        long purchaseId,
        CancellationToken cancellationToken)
        => await purchases.FindWithin(reach, purchaseId, cancellationToken)
        ?? throw ExpensesException.For(
            ApplicationErrors.PurchaseNotFound,
            $"There is no purchase with identifier {purchaseId}.",
            ("id", purchaseId));

    /// <summary>
    /// A receipt is addressed by its purchase and has no identity of its own (D11), so "not found"
    /// is always a statement about the purchase.
    /// </summary>
    public static Receipt RequireReceipt(this Purchase purchase)
        => purchase.Receipt
        ?? throw ExpensesException.For(
            ApplicationErrors.ReceiptImageNotFound,
            $"Purchase {purchase.Id} has no receipt image.",
            ("purchaseId", purchase.Id));

    /// <summary>
    /// The extraction state of a purchase that carries a receipt of either kind — an image, a fiscal
    /// invoice or both (D35). A purchase with neither has nothing extraction ever read.
    /// </summary>
    public static Purchase.ExtractionState RequireExtraction(this Purchase purchase)
        => purchase.Extraction
        ?? throw ExpensesException.For(
            ApplicationErrors.ReceiptImageNotFound,
            $"Purchase {purchase.Id} has no receipt.",
            ("purchaseId", purchase.Id));
}
