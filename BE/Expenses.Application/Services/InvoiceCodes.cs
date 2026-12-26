using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

/// <summary>
/// The invoice codes a purchase carries, and which of them are exact (add-families D5). Blocking a
/// purchase has no override, so it may rest only on a code a fiscal QR stated or the tax service
/// answered, never on one read as printed text. The one statement of that, so that capturing, saving
/// and marking purchases recorded twice cannot disagree.
/// </summary>
public static class InvoiceCodes
{
    /// <summary>
    /// The fiscal invoice a purchase confirmed from this capture would carry, built from what the caller
    /// resubmits. Empty where the capture read none, which the aggregate then does not keep (D35).
    /// </summary>
    public static FiscalInvoice CarriedBy(string? payload, string? jikr, FiscalInvoice.FiscalSource source)
    {
        var fiscal = FiscalInvoice.Create();
        string? ikof = string.IsNullOrEmpty(payload) ? null : FiscalIdentity.From(payload).Ikof;

        // How the identity was established says which slot it belongs in. A payload the client read
        // is supplied; anything a step established is extracted (D31, D32). No step establishing
        // anything leaves the payload as the client's own reading, which is the ordinary case for a
        // capture that arrived with one.
        if (source is FiscalInvoice.FiscalSource.None or FiscalInvoice.FiscalSource.SuppliedAtUpload)
        {
            fiscal.SupplyIdentifiers(ikof, jikr);
        }
        else if (ikof is not null || jikr is not null)
        {
            fiscal.RecordExtractedIdentifiers(ikof, jikr, source);
        }

        // Retained whether or not anything could be read from it: the unparseable payload is
        // precisely the one a later parser would want back, and it is gone for good once dropped
        // (D32). Confirmation is the first moment a purchase exists to hold it.
        fiscal.RecordPayload(payload, source);

        return fiscal;
    }

    /// <summary>The codes that may block another purchase of the same receipt.</summary>
    public static IReadOnlySet<string> Exact(FiscalInvoice? fiscal) => Codes(fiscal, exactOnly: true);

    /// <summary>
    /// Every code known, exact or not. A payload that is not an address names no invoice, though it is
    /// stored as if it did: a loyalty card shown at two purchases does not make them one.
    /// </summary>
    public static IReadOnlySet<string> Any(FiscalInvoice? fiscal) => Codes(fiscal, exactOnly: false);

    private static HashSet<string> Codes(FiscalInvoice? fiscal, bool exactOnly)
    {
        HashSet<string> codes = new(StringComparer.Ordinal);

        if (fiscal is null)
        {
            return codes;
        }

        string? stated = FiscalIdentity.InvoiceCodeStatedBy(fiscal.FiscalPayload);

        Add(stated);
        Add(fiscal.FiscalIkofSupplied);

        if (!exactOnly || fiscal.FiscalExtractedSource is not FiscalInvoice.FiscalSource.ReadAsText)
        {
            Add(fiscal.FiscalIkofExtracted);
        }

        return codes;

        void Add(string? code)
        {
            if (code is not null && (code == stated || code != fiscal.FiscalPayload))
            {
                codes.Add(code);
            }
        }
    }
}
