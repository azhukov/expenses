using System.ComponentModel;
using Expenses.Application.Dtos;
using Expenses.Application.Services;
using Expenses.Domain.Entities;
using ModelContextProtocol.Server;

namespace Expenses.Mcp.Tools;

/// <summary>
/// Recording and reading purchases. Every tool here delegates to the same use case the HTTP
/// interface calls, which is what makes the two front doors behave identically (D1). Failures are
/// translated once, by the filter in <see cref="ExpensesMcpServer"/>.
/// </summary>
[McpServerToolType]
public sealed class PurchaseTools(PurchaseService purchases)
{
    [McpServerTool(Name = "record_purchase")]
    [Description("""
        Records a purchase and its expense lines in the ledger. Use it whenever the user says they
        bought or paid for something. Safe to call again with the same arguments: a purchase whose
        date, time and amount match one already recorded is returned as it stands rather than
        duplicated, and the result says so. The expense amounts must sum exactly to the purchase
        amount. Reference data is named by code, never by display name.

        A purchase that looks like one another member of the user's family recorded is refused as
        purchase.possible_duplicate, naming it: ask the user whether it is a different purchase, and
        only if they say so call again with that identifier in notDuplicateOf. Never decide that
        yourself.
        """)]
    public async Task<RecordPurchaseToolResult> RecordPurchase(
        [Description("When the purchase happened, as local wall-clock time. No timezone is applied.")]
        DateTime occurredAt,
        [Description("The total paid.")] decimal amount,
        [Description("The lines making up the purchase. Their amounts must sum to the total.")]
        IReadOnlyList<ExpenseArgument> expenses,
        [Description("Where the purchase was made, if known.")] MerchantArgument? merchant = null,
        [Description("Identifiers of purchases the user has said this one is not, after a possible_duplicate refusal named them.")]
        long[]? notDuplicateOf = null,
        CancellationToken cancellationToken = default)
        => RecordPurchaseToolResult.Of(await purchases.Record(
            occurredAt,
            amount,
            [.. expenses.Select(expense => expense.ToCommand())],
            merchant?.ToCommand(),
            notDuplicateOf: notDuplicateOf,
            cancellationToken: cancellationToken));

    [McpServerTool(Name = "confirm_capture")]
    [Description("""
        Confirms a capture вЂ” made over HTTP, since image bytes are never a tool argument here вЂ” into
        a new purchase. Resubmit exactly what the capture response reported (or corrected values,
        where extraction needed fixing): its temporary key and extraction outcome, together with the
        date, amount and expense lines the user is asserting. The promoted image is attached as the
        purchase's receipt, already in that extraction state; nothing further is extracted. A capture
        made from a fiscal QR payload alone has no temporary key: omit it and resubmit the payload
        instead, and the purchase carries that fiscal invoice and no image. A capture naming neither
        is refused. The expense amounts must sum exactly to the purchase amount. The date may be
        omitted only when the capture's fiscal QR decoded an invoice creation timestamp.

        A receipt is recorded once per family: one refused as purchase.invoice_already_recorded
        cannot be recorded again, whatever is passed. Tell the user who recorded it. One refused as
        purchase.possible_duplicate only looks like the purchase it names: ask the user whether it is
        a different one, and only if they say so call again with that identifier in notDuplicateOf.
        Never decide that yourself.
        """)]
    public async Task<RecordPurchaseToolResult> ConfirmCapture(
        [Description("What the capture response reported, to confirm it.")]
        CapturedReceiptArgument capture,
        [Description("The total paid.")] decimal amount,
        [Description("The lines making up the purchase. Their amounts must sum to the total.")]
        IReadOnlyList<ExpenseArgument> expenses,
        [Description("When the purchase happened. Omit only if the capture's fiscal QR decoded a timestamp.")]
        DateTime? occurredAt = null,
        [Description("Where the purchase was made, if known.")] MerchantArgument? merchant = null,
        [Description("Identifiers of purchases the user has said this one is not, after a possible_duplicate refusal named them.")]
        long[]? notDuplicateOf = null,
        CancellationToken cancellationToken = default)
        => RecordPurchaseToolResult.Of(await purchases.Record(
            occurredAt,
            amount,
            [.. expenses.Select(expense => expense.ToCommand())],
            merchant?.ToCommand(),
            capture.ToCommand(),
            notDuplicateOf,
            cancellationToken));

    [McpServerTool(Name = "get_purchase")]
    [Description("""
        Returns one purchase with its expense lines, its merchant and the verbatim merchant text,
        any discounts, and the saving they add up to. Use it when the user asks about a specific
        purchase you already have an identifier for.
        """)]
    public async Task<PurchaseView> GetPurchase(
        [Description("The purchase identifier.")] long id,
        CancellationToken cancellationToken = default)
        => await purchases.Get(id, cancellationToken);

    [McpServerTool(Name = "list_purchases")]
    [Description("""
        Lists purchases in a date range, most recent first. Use it to answer questions about
        spending over a period. Both dates are inclusive; omit them to read the most recent
        purchases. Give a state of NeedsReview to find every purchase whose receipt still needs a
        person to check it, whenever it occurred. Set scope to Family when the user asks what the
        family or household spent, or about someone else in it; recordedBy says who recorded each,
        and isMine whether that is the user. Only the user's own purchases can be changed.
        """)]
    public async Task<IReadOnlyList<PurchaseView>> ListPurchases(
        [Description("Earliest occurrence date to include, inclusive.")] DateOnly? from = null,
        [Description("Latest occurrence date to include, inclusive.")] DateOnly? to = null,
        [Description("How many purchases to skip, for paging.")] int skip = 0,
        [Description("How many purchases to return. At most 200.")] int? take = null,
        [Description("Only purchases in this extraction state: Extracted, NeedsReview, Failed or Reviewed.")]
        Purchase.ExtractionState? state = null,
        [Description("Whose purchases: Mine, the user's own (the default), or Family, every member of their family.")]
        LedgerScope scope = LedgerScope.Mine,
        CancellationToken cancellationToken = default)
        => await purchases.List(from, to, skip, take, state, scope, cancellationToken);

    [McpServerTool(Name = "update_purchase")]
    [Description("""
        Corrects a recorded purchase by stating it whole: its date and time, total, merchant and
        every expense line, which replace what it held. Use it when the user says a purchase is
        wrong, or after checking one that needs review. Read it with get_purchase first and send
        back every line you want kept; a line you leave out is removed, and an omitted merchant is
        cleared. The receipt image and fiscal invoice are kept. The line amounts must sum exactly to
        the total. A date, time and amount already held by another purchase is refused, naming it.
        Revising a purchase that needs review marks it reviewed. Moving it to the date, time and
        amount of a family member's purchase is refused as purchase.possible_duplicate: ask the user
        whether it is a different purchase, and only if they say so call again with that identifier
        in notDuplicateOf. Never decide that yourself.
        """)]
    public async Task<PurchaseView> UpdatePurchase(
        [Description("The identifier of the purchase to revise.")] long purchaseId,
        [Description("When the purchase happened, as local wall-clock time. No timezone is applied.")]
        DateTime occurredAt,
        [Description("The total paid.")] decimal amount,
        [Description("Every line of the purchase as it should now stand. Their amounts must sum to the total.")]
        IReadOnlyList<ExpenseArgument> expenses,
        [Description("Where the purchase was made, if known. Omit to clear it.")] MerchantArgument? merchant = null,
        [Description("Identifiers of purchases the user has said this one is not, after a possible_duplicate refusal named them.")]
        long[]? notDuplicateOf = null,
        CancellationToken cancellationToken = default)
        => await purchases.Update(
            purchaseId,
            occurredAt,
            amount,
            [.. expenses.Select(expense => expense.ToCommand())],
            merchant?.ToCommand(),
            notDuplicateOf,
            cancellationToken);

    [McpServerTool(Name = "delete_purchase")]
    [Description("""
        Deletes one purchase with all of its lines. Deletion is permanent and cannot be undone, so
        confirm with get_purchase that it is the purchase the user means, and that they want it
        gone, before calling this. Its receipt image goes too unless another purchase shares it.
        Categories, units and merchants are kept. Deleting a purchase that no longer exists reports
        that it was not found.
        """)]
    public async Task<DeletePurchaseToolResult> DeletePurchase(
        [Description("The identifier of the purchase to delete.")] long purchaseId,
        CancellationToken cancellationToken = default)
    {
        await purchases.Delete(purchaseId, cancellationToken);

        return new DeletePurchaseToolResult($"Deleted purchase {purchaseId}.", purchaseId);
    }

    [McpServerTool(Name = "mark_purchase_reviewed")]
    [Description("""
        Accepts a purchase whose receipt needs review exactly as it stands, marking it reviewed. Use
        it when the user has checked such a purchase and it is right; to correct it instead, use
        update_purchase, which also marks it reviewed. Only a purchase in NeedsReview can be marked;
        one already reviewed is left as it is.
        """)]
    public async Task<PurchaseView> MarkPurchaseReviewed(
        [Description("The identifier of the purchase to accept.")] long purchaseId,
        CancellationToken cancellationToken = default)
        => await purchases.MarkReviewed(purchaseId, cancellationToken);

    [McpServerTool(Name = "count_purchases")]
    [Description("""
        Returns how many purchases the ledger holds, across every date. Use it when the user asks
        how many purchases have been recorded in total. It changes nothing; clearing the ledger is
        not available over this interface.
        """)]
    public async Task<PurchaseCountToolResult> CountPurchases(CancellationToken cancellationToken = default)
        => new(await purchases.Count(cancellationToken));
}
