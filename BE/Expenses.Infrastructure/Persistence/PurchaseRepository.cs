using System.Globalization;
using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Expenses.Infrastructure.Persistence;

/// <summary>
/// The aggregate root's repository. Expenses come with it and never on their own (D2).
/// </summary>
internal sealed class PurchaseRepository(ExpensesDbContext context) : IPurchaseRepository
{
    public async Task<Purchase?> FindById(int ownerId, long id, CancellationToken cancellationToken = default)
        => await context.Purchases.FirstOrDefaultAsync(
            purchase => purchase.Id == id && purchase.UserId == ownerId,
            cancellationToken);

    public async Task<Purchase?> FindWithin(LedgerReach reach, long id, CancellationToken cancellationToken = default)
        => await Within(reach).FirstOrDefaultAsync(purchase => purchase.Id == id, cancellationToken);

    /// <summary>The fast path of the duplicate guard (D4).</summary>
    public async Task<Purchase?> FindByOccurrenceAndAmount(
        int ownerId,
        DateTime occurredAt,
        decimal amount,
        CancellationToken cancellationToken = default)
        => await context.Purchases.FirstOrDefaultAsync(
            purchase => purchase.UserId == ownerId && purchase.OccurredAt == occurredAt && purchase.Amount == amount,
            cancellationToken);

    /// <remarks>Expense lines go by the cascade on their foreign key; the receipt reference and the
    /// fiscal identity are columns of the row itself.</remarks>
    public void Remove(Purchase purchase) => context.Purchases.Remove(purchase);

    public async Task<Purchase?> FindOtherByOccurrenceAndAmount(
        int ownerId,
        DateTime occurredAt,
        decimal amount,
        long exceptId,
        CancellationToken cancellationToken = default)
        => await context.Purchases.FirstOrDefaultAsync(
            purchase => purchase.UserId == ownerId
                && purchase.Id != exceptId
                && purchase.OccurredAt == occurredAt
                && purchase.Amount == amount,
            cancellationToken);

    /// <summary>
    /// Byte-identical receipts share one file, so removing one purchase's receipt must not remove
    /// a file another purchase is still showing (D11). The index on the storage key is what makes
    /// this a lookup rather than a scan. Deliberately not scoped to an owner: the file is shared by
    /// whoever's purchases refer to it (add-users D8).
    /// </summary>
    public async Task<int> CountByReceiptStorageKey(
        string storageKey,
        CancellationToken cancellationToken = default)
        => await context.Purchases.CountAsync(
            purchase => purchase.Receipt!.StorageKey == storageKey,
            cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceCarrier>> ListInvoiceCarriers(
        LedgerReach reach,
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken = default)
        => codes.Count == 0
            ? []
            : await Within(reach)
                .AsNoTracking()
                .Where(purchase => codes.Contains(purchase.Fiscal!.FiscalIkofSupplied!)
                    || codes.Contains(purchase.Fiscal!.FiscalIkofExtracted!))
                .OrderByDescending(purchase => purchase.OccurredAt)
                .ThenByDescending(purchase => purchase.Id)
                .Select(purchase => new InvoiceCarrier(
                    purchase.Id,
                    purchase.UserId,
                    purchase.OccurredAt,
                    purchase.Amount,
                    purchase.Fiscal!))
                .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Purchase>> ListByOccurrenceAndAmount(
        LedgerReach reach,
        DateTime occurredAt,
        decimal amount,
        CancellationToken cancellationToken = default)
        => await Within(reach)
            .AsNoTracking()
            .Where(purchase => purchase.OccurredAt == occurredAt && purchase.Amount == amount)
            .OrderBy(purchase => purchase.Id)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Most recent first, paged. Both bounds are inclusive dates as a user reads them, so the
    /// upper one becomes an exclusive instant at the start of the following day вЂ” a purchase at
    /// 23:00 on the last day of a month belongs in that month's report.
    /// </summary>
    public async Task<IReadOnlyList<Purchase>> List(
        LedgerReach reach,
        PurchaseListQuery query,
        CancellationToken cancellationToken = default)
        => await InRange(Within(reach), query.From, query.To)
            .Where(purchase => query.State == null || purchase.Extraction == query.State)
            .OrderByDescending(purchase => purchase.OccurredAt)
            .ThenByDescending(purchase => purchase.Id)
            .Skip(query.Skip)
            .Take(query.Take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    /// <remarks>Untracked: an export reads, and nothing it reads is written back.</remarks>
    public async Task<IReadOnlyList<Purchase>> ListForExport(
        LedgerReach reach,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
        => await InRange(Within(reach).AsNoTracking(), from, to)
            .OrderBy(purchase => purchase.OccurredAt)
            .ThenBy(purchase => purchase.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// Always the codes first, in one order, then the occurrence: taking them in the same order every
    /// time is what rules out a deadlock. A hash collision only makes two unrelated saves take turns.
    /// </remarks>
    public async Task LockForSaving(
        IReadOnlyCollection<string> codes,
        DateTime occurredAt,
        decimal amount,
        CancellationToken cancellationToken = default)
    {
        string[] keys =
        [
            .. codes.Order(StringComparer.Ordinal).Select(code => $"invoice:{code}"),
            string.Create(CultureInfo.InvariantCulture, $"purchase:{occurredAt:yyyy-MM-ddTHH:mm:ss.ffffff}:{amount:0.00}"),
        ];

        foreach (string key in keys)
        {
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
                cancellationToken);
        }
    }

    public async Task Add(Purchase purchase, CancellationToken cancellationToken = default)
        => await context.Purchases.AddAsync(purchase, cancellationToken);

    /// <summary><c>user_id = ANY (…)</c>, which the index led by the owner still answers (add-families D2).</summary>
    private IQueryable<Purchase> Within(LedgerReach reach)
    {
        var userIds = reach.UserIds;

        return context.Purchases.Where(purchase => userIds.Contains(purchase.UserId));
    }

    /// <summary>
    /// The one statement of the inclusive range, shared by the listing and the export: the upper
    /// date becomes an exclusive instant at the start of the following day, so the last day counts
    /// whole.
    /// </summary>
    private static IQueryable<Purchase> InRange(IQueryable<Purchase> purchases, DateOnly? from, DateOnly? to)
    {
        if (from is { } lower)
        {
            var start = lower.ToDateTime(TimeOnly.MinValue);
            purchases = purchases.Where(purchase => purchase.OccurredAt >= start);
        }

        if (to is { } upper)
        {
            var endExclusive = upper.AddDays(1).ToDateTime(TimeOnly.MinValue);
            purchases = purchases.Where(purchase => purchase.OccurredAt < endExclusive);
        }

        return purchases;
    }

    /// <inheritdoc />
    public async Task<int> Count(int ownerId, CancellationToken cancellationToken = default)
        => await context.Purchases.CountAsync(purchase => purchase.UserId == ownerId, cancellationToken);

    /// <summary>
    /// One transaction: lock <c>purchases</c> against writes (reads still proceed), count, and either
    /// roll back on a mismatch or read the ids and distinct receipt keys and bulk-delete. The database
    /// cascades <c>expenses</c>; receipt and fiscal data are columns on the row (D2 of
    /// add-clear-all-expenses).
    /// </summary>
    /// <remarks>
    /// The lock is still the whole table: it is what orders the count against concurrent writes, and
    /// a clear is rare enough that briefly holding up another user's write costs nothing (add-users).
    /// </remarks>
    public async Task<PurchaseClearOutcome> DeleteAllIfCountIs(int ownerId, int expected, CancellationToken cancellationToken = default)
    {
        var owned = context.Purchases.Where(purchase => purchase.UserId == ownerId);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // SHARE ROW EXCLUSIVE conflicts with the ROW EXCLUSIVE every insert, update and delete takes,
        // and with itself, but not with reads. A write already in flight is waited for and then
        // counted; one that starts later waits for the commit and lands in the empty ledger.
        await context.Database.ExecuteSqlRawAsync(
            "LOCK TABLE purchases IN SHARE ROW EXCLUSIVE MODE",
            cancellationToken);

        int count = await owned.CountAsync(cancellationToken);

        if (count != expected)
        {
            await transaction.RollbackAsync(cancellationToken);
            return PurchaseClearOutcome.Mismatch(count);
        }

        var ids = await owned
            .Select(purchase => purchase.Id)
            .ToListAsync(cancellationToken);

        var storageKeys = await owned
            .Where(purchase => purchase.Receipt!.StorageKey != null)
            .Select(purchase => purchase.Receipt!.StorageKey)
            .Distinct()
            .ToListAsync(cancellationToken);

        await owned.ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new PurchaseClearOutcome(count, Deleted: true, ids, storageKeys);
    }
}
