using System.Globalization;
using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

/// <summary>Recording and reading purchases (D1).</summary>
public sealed class PurchaseService(
    IPurchaseRepository purchases,
    ICategoryRepository categories,
    IUnitRepository units,
    IUnitAliasRepository aliases,
    MerchantService merchants,
    ITemporaryReceiptStore tempStore,
    IReceiptImageStore images,
    IUnitOfWork unitOfWork,
    IExtractionCandidateStore candidates,
    ICurrentUser currentUser,
    LedgerReaches reaches)
{
    private readonly PurchaseViews _views = new(purchases, reaches);

    private readonly DuplicateGuard _duplicates = new(purchases, reaches);

    /// <summary>The page size a caller gets when it asks for none.</summary>
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;

    /// <summary>
    /// Records a purchase, absorbing a repeated submission of the same request (D3, D4). Confirming a
    /// capture is folded into the same call: a purchase is created whole, with its receipt attached
    /// from the moment it exists, never in a separate step afterward. <paramref name="occurredAt"/>
    /// may be omitted only when confirming a capture whose fiscal QR decoded an invoice creation
    /// timestamp: a manually recorded purchase always states its own date (D5).
    ///
    /// A receipt the family has recorded already is <see cref="ApplicationErrors.PurchaseInvoiceAlreadyRecorded"/>,
    /// with no override. One that only looks the same is <see cref="ApplicationErrors.PurchasePossibleDuplicate"/>
    /// until its identifier is given in <paramref name="notDuplicateOf"/> (add-families D6, D7).
    /// </summary>
    public async Task<RecordPurchaseResult> Record(
        DateTime? occurredAt,
        decimal amount,
        IReadOnlyList<ExpenseCommand> expenses,
        MerchantCommand? merchant = null,
        CapturedReceiptCommand? capture = null,
        IReadOnlyCollection<long>? notDuplicateOf = null,
        CancellationToken cancellationToken = default)
    {
        if (expenses.Count == 0)
        {
            throw ExpensesException.For(
                ApplicationErrors.PurchaseNoExpenses,
                "A purchase requires at least one expense.");
        }

        // A capture is identified by the image it stored or, where it stored none, by the payload it
        // was read from (D38). One that names neither describes nothing that was captured.
        if (capture is { TempKey: null } && string.IsNullOrWhiteSpace(capture.FiscalPayload))
        {
            throw ExpensesException.For(
                ApplicationErrors.CaptureIdentityRequired,
                "A capture is confirmed by the temporary key of its image or by the fiscal QR payload it was read from.");
        }

        // Reviewed is where a person's review leaves a purchase; extraction never reaches it, so no
        // capture can have reported it (add-purchase-review-and-edit, D5).
        if (capture is { State: Purchase.ExtractionState.Reviewed })
        {
            throw ExpensesException.For(
                ApplicationErrors.CaptureStateInvalid,
                "A capture reports Extracted, NeedsReview or Failed; Reviewed is reached only by reviewing a recorded purchase.",
                ("state", capture.State.ToString()));
        }

        var resolvedOccurredAt = ResolveOccurrence(occurredAt, capture);

        var fiscal = capture is { } read
            ? InvoiceCodes.CarriedBy(read.FiscalPayload, read.Jikr, read.FiscalSource)
            : null;

        RecordPurchaseResult result;
        try
        {
            // Checked and saved as one, behind a lock on the receipt: of two members saving it at once,
            // the second waits and then finds the first one's purchase (add-families D8).
            result = await unitOfWork.InTransaction(
                async cancellation =>
                {
                    await purchases.LockForSaving(InvoiceCodes.Any(fiscal), resolvedOccurredAt, amount, cancellation);

                    return await RecordOnce(
                        resolvedOccurredAt,
                        amount,
                        expenses,
                        merchant,
                        capture,
                        fiscal,
                        notDuplicateOf,
                        cancellation);
                },
                cancellationToken);
        }
        catch (DuplicatePurchaseException)
        {
            // The unique index is what makes the guarantee true whatever wrote the other purchase
            // (D4). The winner is what both callers asked for, so it is read back, now that the failed
            // transaction is over, and returned as a success. The capture, if any, was promoted before
            // the save was refused: its bytes are safely in the permanent store either way.
            var winner = await purchases.FindByOccurrenceAndAmount(currentUser.Id, resolvedOccurredAt, amount, cancellationToken)
                ?? throw ExpensesException.For(
                    ApplicationErrors.PurchaseNotFound,
                    "A purchase with this occurrence and amount was recorded concurrently but cannot be read back.",
                    ("occurredAt", resolvedOccurredAt),
                    ("amount", amount));

            await DiscardCapture(capture, cancellationToken);

            return await AlreadyRecorded(winner, cancellationToken);
        }

        // Only once the purchase is committed: a capture whose purchase was not kept can be confirmed again.
        if (!result.AlreadyRecorded)
        {
            await DiscardCapture(capture, cancellationToken);
        }

        return result;
    }

    /// <summary>The checks and the save of one new purchase, in the order add-families D6 gives them.</summary>
    private async Task<RecordPurchaseResult> RecordOnce(
        DateTime occurredAt,
        decimal amount,
        IReadOnlyList<ExpenseCommand> expenses,
        MerchantCommand? merchant,
        CapturedReceiptCommand? capture,
        FiscalInvoice? fiscal,
        IReadOnlyCollection<long>? notDuplicateOf,
        CancellationToken cancellationToken)
    {
        // The caller's own repeat comes first, so that a retried confirmation succeeds rather than
        // being refused as its own duplicate.
        if (await purchases.FindByOccurrenceAndAmount(currentUser.Id, occurredAt, amount, cancellationToken) is { } already)
        {
            return await AlreadyRecorded(already, cancellationToken);
        }

        // Before anything is written or promoted, so a refusal leaves the capture as it was.
        await _duplicates.RejectRecorded(fiscal, occurredAt, amount, notDuplicateOf, cancellationToken);

        // Confirming a capture, a person has seen and could correct only some of each line; a rule
        // broken by a value they never saw is reported to them rather than refusing the purchase.
        // A purchase recorded by hand states every value it sends, so there it is still a refusal.
        var warnings = capture is null ? null : new List<string>();
        var lines = await ExpenseAssembly.Build(expenses, categories, units, aliases, cancellationToken, warnings);
        Reconcile(amount, lines);

        // Resolved only once the submission is known to be new, so a repeated request cannot add a
        // merchant as a side effect of being ignored.
        var resolvedMerchant = merchant is { } named
            ? await merchants.Resolve(named.Text, named.TaxId, cancellationToken)
            : null;

        // Promoted only once every rejection that must leave the capture untouched has already
        // happened: a reconciliation failure above never touches the temporary store (D11, D12).
        var receipt = capture?.TempKey is { } toPromote
            ? await Promote(toPromote, cancellationToken)
            : null;

        Purchase purchase;
        try
        {
            purchase = Purchase.Record(
                currentUser.Id,
                occurredAt,
                amount,
                lines,
                resolvedMerchant?.Merchant.Id,
                merchant?.Text,
                receipt,
                fiscal,
                capture?.State,
                capture?.FailureReason);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw DomainErrorTranslation.Purchase(exception);
        }

        await purchases.Add(purchase, cancellationToken);
        await unitOfWork.SaveChanges(cancellationToken);

        return new RecordPurchaseResult(
            await _views.Of(purchase, cancellationToken),
            AlreadyRecorded: false,
            resolvedMerchant is null ? null : MerchantView.Of(resolvedMerchant.Merchant),
            resolvedMerchant?.NewlyAdded ?? false)
        {
            Warnings = warnings ?? [],
        };
    }

    private async Task DiscardCapture(CapturedReceiptCommand? capture, CancellationToken cancellationToken)
    {
        if (capture?.TempKey is { } key)
        {
            await tempStore.Delete(currentUser.Id, key, cancellationToken);
        }
    }

    /// <summary>
    /// Revises a purchase as a whole: occurrence, amount, merchant and lines are replaced together,
    /// under every rule recording applies (D1, D3 of add-purchase-review-and-edit). An omitted
    /// merchant leaves the purchase with none; the receipt and fiscal invoice are kept. An unknown
    /// <paramref name="id"/> is <see cref="ApplicationErrors.PurchaseNotFound"/>. An occurrence and
    /// amount held by a different purchase is <see cref="ApplicationErrors.PurchaseOccurrenceConflict"/>,
    /// naming it in <c>conflictingPurchaseId</c>, whether the query finds it first or the unique index
    /// does at save; unlike recording, it is never absorbed. A revision is a person's review, so a
    /// purchase in NeedsReview moves to Reviewed. Moving it onto another family member's occurrence and
    /// amount is <see cref="ApplicationErrors.PurchasePossibleDuplicate"/> until that purchase is named in
    /// <paramref name="notDuplicateOf"/> (add-families D6).
    /// </summary>
    public async Task<PurchaseView> Update(
        long id,
        DateTime occurredAt,
        decimal amount,
        IReadOnlyList<ExpenseCommand> expenses,
        MerchantCommand? merchant = null,
        IReadOnlyCollection<long>? notDuplicateOf = null,
        CancellationToken cancellationToken = default)
    {
        var purchase = await purchases.Require(reaches, id, cancellationToken);

        if (expenses.Count == 0)
        {
            throw ExpensesException.For(
                ApplicationErrors.PurchaseNoExpenses,
                "A purchase requires at least one expense.");
        }

        var revisedOccurredAt = DateTime.SpecifyKind(occurredAt, DateTimeKind.Unspecified);

        try
        {
            // One transaction behind the lock on the time and amount, as for recording (add-families D8).
            await unitOfWork.InTransaction(
                async cancellation =>
                {
                    await purchases.LockForSaving([], revisedOccurredAt, amount, cancellation);
                    await ReviseOnce(purchase, revisedOccurredAt, amount, expenses, merchant, notDuplicateOf, cancellation);

                    return true;
                },
                cancellationToken);
        }
        catch (DuplicatePurchaseException)
        {
            // Another writer took the pair between the query and this update; the index decided, and
            // the loser is told who won exactly as the query would have told it.
            var winner = await purchases.FindOtherByOccurrenceAndAmount(currentUser.Id, revisedOccurredAt, amount, id, cancellationToken);

            throw OccurrenceConflict(winner, revisedOccurredAt, amount);
        }

        return await _views.Of(purchase, cancellationToken);
    }

    /// <summary>The checks and the save of one revision.</summary>
    private async Task ReviseOnce(
        Purchase purchase,
        DateTime occurredAt,
        decimal amount,
        IReadOnlyList<ExpenseCommand> expenses,
        MerchantCommand? merchant,
        IReadOnlyCollection<long>? notDuplicateOf,
        CancellationToken cancellationToken)
    {
        // The fast path, as for recording, except that a match is a refusal: the person is editing
        // this purchase, and folding it silently into another would lose what they just typed.
        if (await purchases.FindOtherByOccurrenceAndAmount(currentUser.Id, occurredAt, amount, purchase.Id, cancellationToken) is { } other)
        {
            throw OccurrenceConflict(other, occurredAt, amount);
        }

        // Asked only when the purchase moves: correcting a line on one already said to be different
        // would otherwise ask again every time (add-families D6).
        if (purchase.OccurredAt != occurredAt || purchase.Amount != amount)
        {
            await _duplicates.RejectAlike(occurredAt, amount, notDuplicateOf, cancellationToken);
        }

        HashSet<(string Printed, long UnitId)> carried =
        [
            .. purchase.Expenses
                .Where(expense => expense.UnitId.HasValue)
                .Select(expense => (Printed: UnitText.Normalise(expense.UnitRaw), UnitId: expense.UnitId!.Value))
                .Where(pair => pair.Printed is not null)
                .Select(pair => (pair.Printed!, pair.UnitId)),
        ];

        var lines = await ExpenseAssembly.Build(
            expenses,
            categories,
            units,
            aliases,
            cancellationToken,
            carried: carried);
        Reconcile(amount, lines);

        var resolvedMerchant = merchant is { } named
            ? await merchants.Resolve(named.Text, named.TaxId, cancellationToken)
            : null;

        try
        {
            purchase.Revise(occurredAt, amount, lines, resolvedMerchant?.Merchant.Id, merchant?.Text);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw DomainErrorTranslation.Purchase(exception);
        }

        await unitOfWork.SaveChanges(cancellationToken);
    }

    /// <summary>
    /// Deletes one purchase with its lines, receipt reference and fiscal identity. An unknown
    /// <paramref name="id"/>, a repeat included, is <see cref="ApplicationErrors.PurchaseNotFound"/>.
    /// After the delete commits, candidates held for it are discarded and its receipt file is removed
    /// when no remaining purchase shares it — the reference first, then the file, as for clearing
    /// (D3 of add-purchase-review-and-edit). A file that cannot be removed does not fail the delete,
    /// which has happened; it is left unreferenced and safe to discard.
    /// </summary>
    public async Task Delete(long id, CancellationToken cancellationToken = default)
    {
        var purchase = await purchases.Require(reaches, id, cancellationToken);
        string? storageKey = purchase.Receipt?.StorageKey;

        purchases.Remove(purchase);
        await unitOfWork.SaveChanges(cancellationToken);
        await candidates.Discard(id, cancellationToken);

        if (storageKey is not null)
        {
            // Not reported: a single delete answers with no body, and what is left behind is
            // unreferenced and safe to discard.
            await DisposeUnreferenced([storageKey], cancellationToken);
        }
    }

    /// <summary>
    /// A person accepting a purchase extraction was unsure of, unchanged: NeedsReview becomes
    /// Reviewed, and a purchase already Reviewed is left as it is. Any other state, or none, is
    /// <see cref="ApplicationErrors.PurchaseReviewNotAwaiting"/> naming the state found
    /// (D3 of add-purchase-review-and-edit).
    /// </summary>
    public async Task<PurchaseView> MarkReviewed(long id, CancellationToken cancellationToken = default)
    {
        var purchase = await purchases.Require(reaches, id, cancellationToken);

        try
        {
            purchase.MarkReviewed();
        }
        catch (InvalidOperationException exception)
        {
            throw ExpensesException.For(
                ApplicationErrors.PurchaseReviewNotAwaiting,
                exception.Message,
                ("extractionState", purchase.Extraction?.ToString()));
        }

        await unitOfWork.SaveChanges(cancellationToken);

        return await _views.Of(purchase, cancellationToken);
    }

    /// <summary>
    /// Removes each file no purchase references any more, once the deletes that dropped the
    /// references have committed: whatever happens here can only leave an unreferenced file, never a
    /// reference to an absent one (D11). The re-count protects a file a purchase recorded since has
    /// already started to share again. Returns the files that could not be removed: the purchases
    /// are already gone, so failing now would report an error for a delete that happened, and the
    /// leftovers are unreferenced and safe to discard.
    /// </summary>
    private async Task<List<string>> DisposeUnreferenced(
        IEnumerable<string> storageKeys,
        CancellationToken cancellationToken)
    {
        List<string> notRemoved = [];

        foreach (string storageKey in storageKeys)
        {
            if (await purchases.CountByReceiptStorageKey(storageKey, cancellationToken) > 0)
            {
                continue;
            }

            try
            {
                await images.Delete(storageKey, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                notRemoved.Add(storageKey);
            }
        }

        return notRemoved;
    }

    private static ExpensesException OccurrenceConflict(Purchase? other, DateTime occurredAt, decimal amount)
        => ExpensesException.For(
            ApplicationErrors.PurchaseOccurrenceConflict,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Purchase {other?.Id} already occurred at {occurredAt:yyyy-MM-dd HH:mm} for {amount}. Nothing was changed."),
            ("conflictingPurchaseId", other?.Id),
            ("occurredAt", occurredAt),
            ("amount", amount));

    /// <summary>
    /// Returns one purchase with its expense lines, merchant and derived saving: the caller's own, or
    /// one a member of their family recorded (add-families D3).
    /// </summary>
    public async Task<PurchaseView> Get(long id, CancellationToken cancellationToken = default)
    {
        var family = await reaches.Family(cancellationToken);
        var purchase = await purchases.RequireWithin(family, id, cancellationToken);

        // Reading a purchase answers "has the receipt been read yet" in the same read: the receipt
        // is columns on the purchase, not a row to join (D11).
        return (await _views.Of([purchase], family, cancellationToken))[0];
    }

    /// <summary>How many purchases the ledger holds, across every date.</summary>
    public Task<int> Count(CancellationToken cancellationToken = default)
        => purchases.Count(currentUser.Id, cancellationToken);

    /// <summary>
    /// Deletes every purchase, but only when the caller states how many it expects to delete and the
    /// ledger still holds exactly that many (D1 of add-clear-all-expenses). In order: a missing
    /// <paramref name="expectedCount"/> is <see cref="ApplicationErrors.PurchaseClearExpectedCountRequired"/>;
    /// a negative one is <see cref="ApplicationErrors.PurchaseClearExpectedCountInvalid"/>; a stale one is
    /// <see cref="ApplicationErrors.PurchaseClearCountMismatch"/>, naming the count found, with nothing
    /// deleted. After the delete commits, candidates held for the deleted purchases are discarded and
    /// each receipt file no remaining purchase references is deleted — the reference first, then the
    /// file, as for a single receipt (D3). A file that cannot be deleted does not fail the clear; it
    /// is reported in the result. Categories, units, aliases, merchants and temporary captures are not
    /// touched.
    /// </summary>
    public async Task<ClearLedgerResult> ClearAll(int? expectedCount, CancellationToken cancellationToken = default)
    {
        if (expectedCount is not { } expected)
        {
            throw ExpensesException.For(
                ApplicationErrors.PurchaseClearExpectedCountRequired,
                "State how many purchases you expect to delete. Nothing was deleted.",
                ("expectedCount", null));
        }

        if (expected < 0)
        {
            throw ExpensesException.For(
                ApplicationErrors.PurchaseClearExpectedCountInvalid,
                "The number of purchases to delete cannot be negative. Nothing was deleted.",
                ("expectedCount", expected));
        }

        var outcome = await purchases.DeleteAllIfCountIs(currentUser.Id, expected, cancellationToken);

        if (!outcome.Deleted)
        {
            throw ExpensesException.For(
                ApplicationErrors.PurchaseClearCountMismatch,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The ledger holds {outcome.CountBefore} purchases, not {expected}. Nothing was deleted."),
                ("expectedCount", expected),
                ("currentCount", outcome.CountBefore));
        }

        foreach (long id in outcome.PurchaseIds)
        {
            await candidates.Discard(id, cancellationToken);
        }

        var notRemoved = await DisposeUnreferenced(outcome.ReceiptStorageKeys, cancellationToken);

        return new ClearLedgerResult(outcome.CountBefore, notRemoved);
    }

    /// <summary>
    /// Date-range filtering, most recent first, paged. Both bounds are inclusive dates. The caller's
    /// own purchases, or their whole family's when <paramref name="scope"/> asks (add-families D3).
    /// </summary>
    public async Task<IReadOnlyList<PurchaseView>> List(
        DateOnly? from = null,
        DateOnly? to = null,
        int skip = 0,
        int? take = null,
        Purchase.ExtractionState? state = null,
        LedgerScope scope = LedgerScope.Mine,
        CancellationToken cancellationToken = default)
    {
        int resolvedTake = take ?? DefaultPageSize;

        if (resolvedTake is < 1 || resolvedTake > MaxPageSize)
        {
            throw ExpensesException.For(
                ApplicationErrors.ListingPageSizeInvalid,
                $"A page holds between 1 and {MaxPageSize} purchases.",
                ("take", resolvedTake));
        }

        if (skip < 0)
        {
            throw ExpensesException.For(
                ApplicationErrors.ListingPageSizeInvalid,
                "A page cannot start before the first purchase.",
                ("skip", skip));
        }

        RejectInvertedRange(from, to);

        // Both bounds are inclusive dates, as a user reads them; the repository turns the upper
        // bound into an exclusive instant so that a purchase late on the last day is included.
        var family = await reaches.Family(cancellationToken);
        var listed = await purchases.List(
            scope is LedgerScope.Family ? family : reaches.Mine,
            new PurchaseListQuery(from, to, skip, resolvedTake, state),
            cancellationToken);

        return await _views.Of(listed, family, cancellationToken);
    }

    /// <summary>
    /// Every expense line of the purchases in an inclusive date range, or of every purchase when no
    /// range is given, as export rows (D1 of add-csv-export). An inverted range is rejected with the
    /// listing's own error. Purchases come oldest first, lines in the order they were recorded, and
    /// merchant, category and unit are named — deactivated ones included — falling back to the
    /// verbatim text where nothing was matched. Unpaged, and it changes nothing. Covers the
    /// caller's own purchases, or their family's when <paramref name="scope"/> asks (add-families D3).
    /// </summary>
    public async Task<IReadOnlyList<ExportLine>> Export(
        DateOnly? from = null,
        DateOnly? to = null,
        LedgerScope scope = LedgerScope.Mine,
        CancellationToken cancellationToken = default)
    {
        RejectInvertedRange(from, to);

        var reach = await reaches.For(scope, cancellationToken);
        var exported = await purchases.ListForExport(reach, from, to, cancellationToken);

        // One read of each dictionary, whatever the row count. Inactive entries are included: a
        // purchase made at a merchant since retired still happened there.
        var merchantNames = (await merchants.List(includeInactive: true, cancellationToken))
            .ToDictionary(merchant => merchant.Id, merchant => merchant.Name);
        var categoryNames = (await categories.List(includeInactive: true, cancellationToken))
            .ToDictionary(category => category.Id, category => category.Name);
        var unitSymbols = (await units.List(includeInactive: true, cancellationToken))
            .ToDictionary(unit => unit.Id, unit => unit.Symbol);

        return [.. exported.SelectMany(purchase =>
        {
            string? merchant = NameOf(purchase.MerchantId, merchantNames) ?? purchase.MerchantRaw;

            // The database does not promise the order an included collection arrives in; the
            // identifier is the order the lines were recorded in.
            return purchase.Expenses
                .OrderBy(expense => expense.Id)
                .Select(expense => new ExportLine(
                    purchase.Id,
                    purchase.OccurredAt,
                    merchant,
                    expense.Description,
                    expense.Quantity,
                    NameOf(expense.UnitId, unitSymbols) ?? expense.UnitRaw,
                    expense.UnitPrice,
                    expense.ListUnitPrice,
                    expense.DiscountAmount,
                    NameOf(expense.CategoryId, categoryNames) ?? expense.CategoryRaw,
                    expense.Amount,
                    reach.RecordedBy(purchase)));
        })];
    }

    /// <summary>
    /// The one statement of what an inverted range is and how it is reported, shared by the listing
    /// and the export so that the same request gets the same answer from either (ledger-export).
    /// </summary>
    private static string? NameOf(long? id, Dictionary<long, string> names)
        => id is { } known && names.TryGetValue(known, out string? name) ? name : null;

    private static void RejectInvertedRange(DateOnly? from, DateOnly? to)
    {
        if (from is { } lower && to is { } upper && upper < lower)
        {
            throw ExpensesException.For(
                ApplicationErrors.ListingRangeInvalid,
                "The end of the range falls before its start.",
                ("from", lower),
                ("to", upper));
        }
    }

    /// <summary>
    /// Reads the temporary capture, promotes its bytes into the permanent store, and returns the
    /// image referring to them. The extraction state it reached at capture belongs to the purchase
    /// (D35).
    /// </summary>
    private async Task<Receipt> Promote(Guid tempKey, CancellationToken cancellationToken)
    {
        byte[] bytes = await tempStore.Read(currentUser.Id, tempKey, cancellationToken)
            ?? throw ExpensesException.For(
                ApplicationErrors.CaptureNotFound,
                $"No capture was found for key {tempKey}. It may already have been confirmed, "
                + "or removed by the daily cleanup.",
                ("tempKey", tempKey));

        var stored = await images.Save(bytes, cancellationToken);

        try
        {
            return stored.AsReceipt();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw DomainErrorTranslation.Receipt(exception);
        }
    }

    /// <summary>What the capture's fiscal QR payload states, or nothing where it carried none.</summary>
    private static FiscalIdentifiers Identifiers(CapturedReceiptCommand? capture)
        => capture?.FiscalPayload is { Length: > 0 } payload
            ? FiscalIdentity.From(payload)
            : FiscalIdentifiers.None;

    /// <summary>
    /// The caller's own date, else the invoice creation timestamp a fiscal QR decoded at capture,
    /// else rejected: a purchase always has a date, and nothing else is trusted to supply one (D5).
    /// </summary>
    private static DateTime ResolveOccurrence(DateTime? occurredAt, CapturedReceiptCommand? capture)
    {
        if (occurredAt is { } supplied)
        {
            return DateTime.SpecifyKind(supplied, DateTimeKind.Unspecified);
        }

        // Read from the payload rather than sent as a field of its own: the payload states it, and
        // one parser reads this format (D30).
        if (Identifiers(capture).CreatedAt is { Length: > 0 } fiscal
            && DateTimeOffset.TryParse(fiscal, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            // No conversion is applied: the wall-clock component the receipt printed is what is
            // kept, exactly as a caller-supplied DateTime is (D5).
            return DateTime.SpecifyKind(parsed.DateTime, DateTimeKind.Unspecified);
        }

        throw ExpensesException.For(
            ApplicationErrors.PurchaseOccurrenceRequired,
            "A purchase requires a date. Supply one, or confirm a capture whose fiscal QR decoded one.");
    }

    /// <summary>
    /// The existing purchase is returned exactly as it stands: its expenses are not appended to or
    /// replaced, and neither is its merchant. A repeated request is absorbed, not applied (D3).
    /// </summary>
    private async Task<RecordPurchaseResult> AlreadyRecorded(Purchase existing, CancellationToken cancellationToken)
        => new(await _views.Of(existing, cancellationToken), AlreadyRecorded: true);

    /// <summary>
    /// Checked here as well as inside the aggregate, so that the error can carry both amounts вЂ”
    /// the aggregate signals with a framework exception and holds no error codes (D22).
    /// </summary>
    private static void Reconcile(decimal amount, IReadOnlyList<Expense> lines)
    {
        decimal total = lines.Sum(line => line.Amount);
        if (total == amount)
        {
            return;
        }

        throw ExpensesException.For(
            ApplicationErrors.PurchaseReconciliationMismatch,
            $"The purchase amount is {amount} while its expenses sum to {total}.",
            ("amount", amount),
            ("expensesTotal", total));
    }
}
