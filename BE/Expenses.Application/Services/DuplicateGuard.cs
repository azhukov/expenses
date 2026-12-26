using System.Globalization;
using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

/// <summary>
/// Whether the family's ledger holds a receipt already (add-families D5 to D7). An exact invoice code
/// is refused outright. Anything less certain is refused until the caller names the match as a
/// different purchase, one match at a time, so nothing is waved through that nobody was shown.
/// </summary>
internal sealed class DuplicateGuard(IPurchaseRepository purchases, LedgerReaches reaches)
{
    /// <summary>For a new purchase, once it is known not to repeat one of the caller's own.</summary>
    public async Task RejectRecorded(
        FiscalInvoice? fiscal,
        DateTime occurredAt,
        decimal amount,
        IReadOnlyCollection<long>? notDuplicateOf,
        CancellationToken cancellationToken)
    {
        var family = await reaches.Family(cancellationToken);
        var exact = InvoiceCodes.Exact(fiscal);
        var carriers = await Carriers(family, InvoiceCodes.Any(fiscal), cancellationToken);

        if (carriers.FirstOrDefault(carrier => exact.Overlaps(InvoiceCodes.Exact(carrier.Fiscal))) is { } recorded)
        {
            throw Conflict(
                ApplicationErrors.PurchaseInvoiceAlreadyRecorded,
                "This receipt is already recorded",
                "A receipt is recorded once per family, and nothing was recorded now.",
                family,
                recorded.PurchaseId,
                recorded.UserId,
                recorded.OccurredAt,
                recorded.Amount);
        }

        if (carriers.FirstOrDefault(carrier => !Named(notDuplicateOf, carrier.PurchaseId)) is { } doubtful)
        {
            throw PossibleDuplicate(family, doubtful.PurchaseId, doubtful.UserId, doubtful.OccurredAt, doubtful.Amount);
        }

        await RejectAlike(family, occurredAt, amount, notDuplicateOf, cancellationToken);
    }

    /// <summary>
    /// For a purchase moved to another time or amount, which cannot change its invoice (D6): another
    /// member's purchase that now looks the same.
    /// </summary>
    public async Task RejectAlike(
        DateTime occurredAt,
        decimal amount,
        IReadOnlyCollection<long>? notDuplicateOf,
        CancellationToken cancellationToken)
        => await RejectAlike(await reaches.Family(cancellationToken), occurredAt, amount, notDuplicateOf, cancellationToken);

    /// <summary>
    /// What a capture's reviewer is told: the family's purchase already carrying this invoice, one that
    /// prevents confirming before one that does not, and otherwise the most recent.
    /// </summary>
    /// <param name="carried">What confirming the capture would record, which is what decides whether it is refused.</param>
    /// <param name="established">The code the capture established, however it did.</param>
    public async Task<AlreadyRecordedInvoice?> Find(
        FiscalInvoice carried,
        string? established,
        CancellationToken cancellationToken)
    {
        var exact = InvoiceCodes.Exact(carried);
        var codes = new HashSet<string>(exact, StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(established))
        {
            codes.Add(established.Trim());
        }

        var family = await reaches.Family(cancellationToken);
        var carriers = await purchases.ListInvoiceCarriers(family, codes, cancellationToken);
        var preventing = carriers.FirstOrDefault(carrier => exact.Overlaps(InvoiceCodes.Exact(carrier.Fiscal)));

        return (preventing ?? carriers.FirstOrDefault()) is { } earlier
            ? new AlreadyRecordedInvoice(
                earlier.PurchaseId,
                earlier.OccurredAt,
                earlier.Amount,
                family.EmailOf(earlier.UserId),
                family.IsMine(earlier.UserId),
                PreventsConfirmation: preventing is not null)
            : null;
    }

    private static bool Named(IReadOnlyCollection<long>? notDuplicateOf, long purchaseId)
        => notDuplicateOf?.Contains(purchaseId) ?? false;

    private static ExpensesException PossibleDuplicate(
        LedgerReach family,
        long purchaseId,
        int userId,
        DateTime occurredAt,
        decimal amount)
        => Conflict(
            ApplicationErrors.PurchasePossibleDuplicate,
            "This may be a purchase already recorded",
            "Nothing was saved. If the user says it is a different purchase, submit it again naming that identifier in notDuplicateOf.",
            family,
            purchaseId,
            userId,
            occurredAt,
            amount);

    /// <summary>
    /// The message carries everything the fields do, because an assistant is given only the message.
    /// </summary>
    private static ExpensesException Conflict(
        string code,
        string claim,
        string consequence,
        LedgerReach family,
        long purchaseId,
        int userId,
        DateTime occurredAt,
        decimal amount)
        => ExpensesException.For(
            code,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{claim}: purchase {purchaseId}, {amount} on {occurredAt:yyyy-MM-dd HH:mm}, recorded by {family.EmailOf(userId)}. {consequence}"),
            ("purchaseId", purchaseId),
            ("occurredAt", occurredAt),
            ("amount", amount),
            ("recordedBy", family.EmailOf(userId)),
            ("isMine", family.IsMine(userId)));

    /// <summary>
    /// The family's purchases sharing one of these codes, most recent first. A code stored from a
    /// payload that names no invoice matches the query and is dropped here.
    /// </summary>
    private async Task<IReadOnlyList<InvoiceCarrier>> Carriers(
        LedgerReach family,
        IReadOnlySet<string> codes,
        CancellationToken cancellationToken)
        => [.. (await purchases.ListInvoiceCarriers(family, codes, cancellationToken))
            .Where(carrier => codes.Overlaps(InvoiceCodes.Any(carrier.Fiscal)))];

    private async Task RejectAlike(
        LedgerReach family,
        DateTime occurredAt,
        decimal amount,
        IReadOnlyCollection<long>? notDuplicateOf,
        CancellationToken cancellationToken)
    {
        var alike = await purchases.ListByOccurrenceAndAmount(family, occurredAt, amount, cancellationToken);

        // The caller's own is not a question: recording absorbs it and a revision refuses it.
        if (alike.FirstOrDefault(purchase => !family.IsMine(purchase) && !Named(notDuplicateOf, purchase.Id)) is { } match)
        {
            throw PossibleDuplicate(family, match.Id, match.UserId, match.OccurredAt, match.Amount);
        }
    }
}
