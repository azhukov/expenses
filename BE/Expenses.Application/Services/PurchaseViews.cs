using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

/// <summary>
/// Purchases as they are read back, labelled with who recorded each and who else did (add-families D3,
/// D9). One place, because every use case that answers with a purchase owes the reader the same labels.
/// </summary>
internal sealed class PurchaseViews(IPurchaseRepository purchases, LedgerReaches reaches)
{
    public async Task<PurchaseView> Of(Purchase purchase, CancellationToken cancellationToken)
        => (await Of([purchase], await reaches.Family(cancellationToken), cancellationToken))[0];

    /// <param name="read">The purchases, each of them within <paramref name="family"/>.</param>
    /// <param name="family">The caller's whole family, whatever scope was read.</param>
    /// <param name="cancellationToken">Cancels the one query this adds, however many purchases there are.</param>
    public async Task<IReadOnlyList<PurchaseView>> Of(
        IReadOnlyList<Purchase> read,
        LedgerReach family,
        CancellationToken cancellationToken)
    {
        var codes = read.Select(purchase => InvoiceCodes.Exact(purchase.Fiscal)).ToList();
        HashSet<string> asked = [.. codes.SelectMany(code => code)];

        // Someone with no family has nobody else who could have recorded it.
        IReadOnlyList<InvoiceCarrier> carriers = family.UserIds.Count > 1 && asked.Count > 0
            ? await purchases.ListInvoiceCarriers(family, asked, cancellationToken)
            : [];

        return
        [
            .. read.Select((purchase, index) =>
            {
                var other = carriers.FirstOrDefault(carrier => carrier.UserId != purchase.UserId
                    && codes[index].Overlaps(InvoiceCodes.Exact(carrier.Fiscal)));

                return PurchaseView.Of(purchase, family) with
                {
                    AlsoRecordedBy = other is null ? null : family.EmailOf(other.UserId),
                };
            }),
        ];
    }
}
