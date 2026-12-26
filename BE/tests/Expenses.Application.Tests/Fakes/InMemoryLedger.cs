using System.Security.Cryptography;
using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Domain.Entities;

namespace Expenses.Application.Tests.Fakes;

/// <summary>
/// One fake behind every port, so a use-case test reads as an arrangement of the ledger rather
/// than of six mocks. It is deliberately not a stub: the rules the real database enforces and the
/// use cases depend on are enforced here too — identity assignment, the unique index on
/// <c>(user_id, occurred_at, amount)</c> (D4), and content-hash reuse (D11) — because a fake that does not
/// enforce them lets a use case pass while the database rejects it.
/// </summary>
internal sealed class InMemoryLedger :
    IPurchaseRepository,
    ICategoryRepository,
    IUnitRepository,
    IUnitAliasRepository,
    IMerchantRepository,
    IReceiptImageStore,
    ITemporaryReceiptStore,
    IExtractionCandidateStore,
    IUnitOfWork,
    IUserRepository,
    IFamilyRepository,
    ICurrentUser
{
    private readonly List<Purchase> _purchases = [];
    private readonly List<Purchase> _uncommittedPurchases = [];
    private readonly List<Purchase> _removedPurchases = [];
    private readonly List<Category> _categories = [];
    private readonly List<Category> _uncommittedCategories = [];
    private readonly List<Unit> _units = [];
    private readonly List<UnitAlias> _unitAliases = [];
    private readonly List<UnitAlias> _uncommittedUnitAliases = [];
    private readonly List<Merchant> _merchants = [];
    private readonly List<Merchant> _uncommittedMerchants = [];
    private readonly Dictionary<string, byte[]> _files = [];
    private readonly Dictionary<Guid, (int OwnerId, byte[] Content, DateTimeOffset WrittenAt)> _tempFiles = [];

    private readonly Dictionary<long, ExtractionStepResult> _results = [];
    private readonly List<Category> _removedCategories = [];

    private readonly List<User> _users = [User.Create("owner@example.com", isAdmin: true).WithId(1)];
    private readonly List<User> _uncommittedUsers = [];
    private readonly List<Family> _families = [];
    private readonly List<Family> _uncommittedFamilies = [];

    private long _nextId = 1;

    public int SaveCount { get; private set; }

    /// <summary>
    /// A purchase another writer committed between the guard's query and its insert — the case the
    /// unique index exists for (D4). It is committed by the next save, which then rejects.
    /// </summary>
    public Purchase? ConcurrentWinner { get; set; }

    public IReadOnlyList<Purchase> Purchases => _purchases;

    public IReadOnlyList<Merchant> Merchants => _merchants;

    public IReadOnlyList<Category> Categories => _categories;

    /// <summary>The aliases committed so far; one added but never saved is not among them.</summary>
    public IReadOnlyList<UnitAlias> UnitAliases => _unitAliases;

    /// <summary>The files the store holds, by storage key.</summary>
    public IReadOnlyDictionary<string, byte[]> Files => _files;

    public IReadOnlyList<Category> RemovedCategories => _removedCategories;

    /// <summary>Storage keys whose deletion fails, as a locked or vanished file would on disk.</summary>
    public HashSet<string> UndeletableFiles { get; } = new(StringComparer.Ordinal);

    public Category Given(Category category)
    {
        _categories.Add(category.WithId(++_nextId));
        return category;
    }

    public Unit Given(Unit unit)
    {
        _units.Add(unit.WithId(++_nextId));
        return unit;
    }

    public UnitAlias Given(UnitAlias alias)
    {
        _unitAliases.Add(alias.WithId(++_nextId));
        return alias;
    }

    public Merchant Given(Merchant merchant)
    {
        _merchants.Add(merchant.WithId(++_nextId));
        return merchant;
    }

    public User Given(User user)
    {
        _users.Add(user.WithId(++_nextId));
        return user;
    }

    public Family Given(Family family)
    {
        _families.Add(family.WithId(++_nextId));
        return family;
    }

    public Purchase Given(Purchase purchase)
    {
        _purchases.Add(purchase.WithId(++_nextId));
        return purchase;
    }

    public ExtractionStepResult Given(long purchaseId, ExtractionStepResult result)
    {
        _results[purchaseId] = result;
        return result;
    }

    /// <summary>Writes bytes to the permanent store directly, as if a capture had already promoted them.</summary>
    public StoredReceiptFile GivenReceiptFile(byte[] content)
    {
        string contentType = ContentTypeOf(content);
        string storageKey = Convert.ToHexStringLower(SHA256.HashData(content));

        _files[storageKey] = content;

        return new StoredReceiptFile(storageKey, contentType, content.LongLength);
    }

    /// <summary>
    /// Seeds a temporary capture directly, as if a prior call to capture had produced it: the current
    /// user's, unless another owner is named.
    /// </summary>
    public Guid GivenTemporaryCapture(byte[] content, DateTimeOffset? writtenAt = null, int? ownerId = null)
    {
        var key = Guid.NewGuid();
        _tempFiles[key] = (ownerId ?? CurrentUserId, content, writtenAt ?? DateTimeOffset.UtcNow);

        return key;
    }

    public bool HasTemporaryCapture(Guid key) => _tempFiles.ContainsKey(key);

    public bool HasAnyTemporaryCapture => _tempFiles.Count > 0;

    // ---- ICurrentUser ------------------------------------------------------

    /// <summary>Whom the use cases act as. User 1 unless a test switches to another (add-users D4).</summary>
    public int CurrentUserId { get; set; } = 1;

    public bool CurrentUserIsAdmin { get; set; } = true;

    int ICurrentUser.Id => CurrentUserId;

    bool ICurrentUser.IsAdmin => CurrentUserIsAdmin;

    string ICurrentUser.Email => CurrentUser?.Email ?? $"user-{CurrentUserId}@example.com";

    int? ICurrentUser.FamilyId => CurrentUser?.FamilyId;

    /// <summary>What the signed-in user may read, computed by the real rule over this ledger.</summary>
    public LedgerReaches Reaches => new(this, this);

    private User? CurrentUser => _users.SingleOrDefault(user => user.Id == CurrentUserId);

    // ---- IUnitOfWork -------------------------------------------------------

    /// <summary>No database, so nothing to lock: the work simply runs.</summary>
    public Task<T> InTransaction<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
        => work(cancellationToken);

    public Task SaveChanges(CancellationToken cancellationToken = default)
    {
        SaveCount++;

        if (ConcurrentWinner is { } winner)
        {
            ConcurrentWinner = null;
            _purchases.Add(winner.WithId(++_nextId));
        }

        foreach (var removed in _removedPurchases)
        {
            _purchases.Remove(removed);
        }

        _removedPurchases.Clear();

        foreach (var purchase in _uncommittedPurchases)
        {
            if (_purchases.Any(existing =>
                existing.UserId == purchase.UserId && existing.OccurredAt == purchase.OccurredAt && existing.Amount == purchase.Amount))
            {
                _uncommittedPurchases.Clear();
                throw new DuplicatePurchaseException(purchase.OccurredAt, purchase.Amount);
            }

            _purchases.Add(purchase.WithId(++_nextId));
        }

        _uncommittedPurchases.Clear();

        // The same index over purchases already committed: a revision that moved one onto another's
        // occurrence and amount is refused at save, as the database refuses the update.
        if (_purchases
            .GroupBy(purchase => (purchase.UserId, purchase.OccurredAt, purchase.Amount))
            .FirstOrDefault(pair => pair.Count() > 1) is { } collided)
        {
            throw new DuplicatePurchaseException(collided.Key.OccurredAt, collided.Key.Amount);
        }

        foreach (var user in _uncommittedUsers)
        {
            _users.Add(user.WithId(++_nextId));
        }

        _uncommittedUsers.Clear();

        foreach (var family in _uncommittedFamilies)
        {
            _families.Add(family.WithId(++_nextId));
        }

        _uncommittedFamilies.Clear();

        foreach (var category in _uncommittedCategories)
        {
            _categories.Add(category.WithId(++_nextId));
        }

        _uncommittedCategories.Clear();

        foreach (var merchant in _uncommittedMerchants)
        {
            _merchants.Add(merchant.WithId(++_nextId));
        }

        _uncommittedMerchants.Clear();

        // The unique index on unit_aliases.alias, enforced here too, so a use case that would
        // write one spelling twice fails in the suite as it would against the database.
        foreach (var alias in _uncommittedUnitAliases)
        {
            if (_unitAliases.Any(existing => existing.Alias == alias.Alias))
            {
                _uncommittedUnitAliases.Clear();
                throw new InvalidOperationException($"unique index ix_unit_aliases_alias: '{alias.Alias}'");
            }

            _unitAliases.Add(alias.WithId(++_nextId));
        }

        _uncommittedUnitAliases.Clear();

        return Task.CompletedTask;
    }

    // ---- IUserRepository ---------------------------------------------------

    Task<User?> IUserRepository.FindById(int id, CancellationToken cancellationToken)
        => Task.FromResult(_users.SingleOrDefault(user => user.Id == id));

    public Task<User?> FindByEmail(string email, CancellationToken cancellationToken = default)
        => Task.FromResult(_users.SingleOrDefault(user => user.Email == email));

    public Task<User?> FindByMcpKeyHash(string hash, CancellationToken cancellationToken = default)
        => Task.FromResult(_users.SingleOrDefault(user => user.McpKeyHash == hash));

    public Task<User?> FindFirstAdministrator(CancellationToken cancellationToken = default)
        => Task.FromResult(_users.Where(user => user.IsAdmin).MinBy(user => user.Id));

    Task<IReadOnlyList<User>> IUserRepository.List(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<User>>([.. _users.OrderBy(user => user.Email, StringComparer.Ordinal)]);

    public Task<int> CountAdministratorsForUpdate(CancellationToken cancellationToken = default)
        => Task.FromResult(_users.Count(user => user.IsAdmin));

    public Task<IReadOnlyList<User>> ListMembers(int familyId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<User>>([.. _users
            .Where(user => user.FamilyId == familyId)
            .OrderBy(user => user.Email, StringComparer.Ordinal)]);

    public Task<IReadOnlyDictionary<int, int>> CountMembers(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<int, int>>(_users
            .Where(user => user.FamilyId is not null)
            .GroupBy(user => user.FamilyId!.Value)
            .ToDictionary(members => members.Key, members => members.Count()));

    Task IUserRepository.Add(User user, CancellationToken cancellationToken)
    {
        _uncommittedUsers.Add(user);
        return Task.CompletedTask;
    }

    void IUserRepository.Remove(User user) => _users.Remove(user);

    // ---- IFamilyRepository -------------------------------------------------

    Task<Family?> IFamilyRepository.FindById(int id, CancellationToken cancellationToken)
        => Task.FromResult(_families.SingleOrDefault(family => family.Id == id));

    Task<Family?> IFamilyRepository.FindByName(string name, CancellationToken cancellationToken)
        => Task.FromResult(_families.SingleOrDefault(family =>
            string.Equals(family.Name, name, StringComparison.OrdinalIgnoreCase)));

    Task<IReadOnlyList<Family>> IFamilyRepository.List(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Family>>([.. _families.OrderBy(family => family.Name, StringComparer.Ordinal)]);

    Task IFamilyRepository.Add(Family family, CancellationToken cancellationToken)
    {
        _uncommittedFamilies.Add(family);
        return Task.CompletedTask;
    }

    void IFamilyRepository.Remove(Family family) => _families.Remove(family);

    // ---- IPurchaseRepository ----------------------------------------------

    public Task<Purchase?> FindById(int ownerId, long id, CancellationToken cancellationToken = default)
        => Task.FromResult(_purchases.SingleOrDefault(purchase => purchase.Id == id && purchase.UserId == ownerId));

    /// <summary>One thread, so nobody to wait for.</summary>
    public Task LockForSaving(
        IReadOnlyCollection<string> codes,
        DateTime occurredAt,
        decimal amount,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<Purchase?> FindWithin(LedgerReach reach, long id, CancellationToken cancellationToken = default)
        => Task.FromResult(Within(reach).SingleOrDefault(purchase => purchase.Id == id));

    private IEnumerable<Purchase> Within(LedgerReach reach)
        => _purchases.Where(purchase => reach.UserIds.Contains(purchase.UserId));

    public Task<Purchase?> FindByOccurrenceAndAmount(
        int ownerId,
        DateTime occurredAt,
        decimal amount,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_purchases.FirstOrDefault(purchase =>
            purchase.UserId == ownerId && purchase.OccurredAt == occurredAt && purchase.Amount == amount));

    public Task<Purchase?> FindOtherByOccurrenceAndAmount(
        int ownerId,
        DateTime occurredAt,
        decimal amount,
        long exceptId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_purchases.FirstOrDefault(purchase =>
            purchase.UserId == ownerId
            && purchase.Id != exceptId
            && purchase.OccurredAt == occurredAt
            && purchase.Amount == amount));

    /// <summary>
    /// Byte-identical receipts share one file, so this is what stops one purchase's deletion
    /// removing a file another is still showing (D11).
    /// </summary>
    public Task<int> CountByReceiptStorageKey(string storageKey, CancellationToken cancellationToken = default)
        => Task.FromResult(_purchases.Count(purchase =>
            purchase.Receipt is { } receipt && receipt.StorageKey == storageKey));

    public Task<IReadOnlyList<InvoiceCarrier>> ListInvoiceCarriers(
        LedgerReach reach,
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<InvoiceCarrier>>([.. Within(reach)
            .Where(purchase => purchase.Fiscal is { } fiscal
                && (codes.Contains(fiscal.FiscalIkofSupplied) || codes.Contains(fiscal.FiscalIkofExtracted)))
            .OrderByDescending(purchase => purchase.OccurredAt)
            .ThenByDescending(purchase => purchase.Id)
            .Select(purchase => new InvoiceCarrier(
                purchase.Id,
                purchase.UserId,
                purchase.OccurredAt,
                purchase.Amount,
                purchase.Fiscal!))]);

    public Task<IReadOnlyList<Purchase>> ListByOccurrenceAndAmount(
        LedgerReach reach,
        DateTime occurredAt,
        decimal amount,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Purchase>>([.. Within(reach)
            .Where(purchase => purchase.OccurredAt == occurredAt && purchase.Amount == amount)
            .OrderBy(purchase => purchase.Id)]);

    public Task<IReadOnlyList<Purchase>> List(
        LedgerReach reach,
        PurchaseListQuery query,
        CancellationToken cancellationToken = default)
    {
        var matching = Within(reach)
            .Where(purchase => query.From is not { } from
                || purchase.OccurredAt >= from.ToDateTime(TimeOnly.MinValue))
            .Where(purchase => query.To is not { } to
                || purchase.OccurredAt < to.AddDays(1).ToDateTime(TimeOnly.MinValue))
            .Where(purchase => query.State is not { } state || purchase.Extraction == state)
            .OrderByDescending(purchase => purchase.OccurredAt)
            .ThenByDescending(purchase => purchase.Id)
            .Skip(query.Skip)
            .Take(query.Take)
            .ToList();

        return Task.FromResult<IReadOnlyList<Purchase>>(matching);
    }

    public Task<IReadOnlyList<Purchase>> ListForExport(
        LedgerReach reach,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var matching = Within(reach)
            .Where(purchase => from is not { } lower
                || purchase.OccurredAt >= lower.ToDateTime(TimeOnly.MinValue))
            .Where(purchase => to is not { } upper
                || purchase.OccurredAt < upper.AddDays(1).ToDateTime(TimeOnly.MinValue))
            .OrderBy(purchase => purchase.OccurredAt)
            .ThenBy(purchase => purchase.Id)
            .ToList();

        return Task.FromResult<IReadOnlyList<Purchase>>(matching);
    }

    public Task Add(Purchase purchase, CancellationToken cancellationToken = default)
    {
        _uncommittedPurchases.Add(purchase);
        return Task.CompletedTask;
    }

    public void Remove(Purchase purchase) => _removedPurchases.Add(purchase);

    public Task<int> Count(int ownerId, CancellationToken cancellationToken = default)
        => Task.FromResult(_purchases.Count(purchase => purchase.UserId == ownerId));

    /// <summary>
    /// All or nothing, as the real transaction is. Expense lines, the receipt reference and the fiscal
    /// identity belong to the purchase object, so removing it removes them.
    /// </summary>
    public Task<PurchaseClearOutcome> DeleteAllIfCountIs(int ownerId, int expected, CancellationToken cancellationToken = default)
    {
        var owned = _purchases.Where(purchase => purchase.UserId == ownerId).ToList();

        if (owned.Count != expected)
        {
            return Task.FromResult(PurchaseClearOutcome.Mismatch(owned.Count));
        }

        var outcome = new PurchaseClearOutcome(
            owned.Count,
            Deleted: true,
            [.. owned.Select(purchase => purchase.Id)],
            [.. owned
                .Select(purchase => purchase.Receipt?.StorageKey)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)]);

        _purchases.RemoveAll(owned.Contains);

        return Task.FromResult(outcome);
    }

    // ---- ICategoryRepository ----------------------------------------------

    Task<Category?> ICategoryRepository.FindById(long id, CancellationToken cancellationToken)
        => Task.FromResult(_categories.FirstOrDefault(category => category.Id == id));

    Task<Category?> ICategoryRepository.FindByCode(string code, CancellationToken cancellationToken)
        => Task.FromResult(_categories.FirstOrDefault(category =>
            string.Equals(category.Code, code, StringComparison.OrdinalIgnoreCase)));

    Task<IReadOnlyList<Category>> ICategoryRepository.List(
        bool includeInactive,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Category>>([.. _categories.Where(category => includeInactive || category.IsActive)]);

    Task<IReadOnlyList<Category>> ICategoryRepository.ActiveChildrenOf(
        long categoryId,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Category>>([.. _categories.Where(category => category.Parent?.Id == categoryId && category.IsActive)]);

    Task ICategoryRepository.Add(Category category, CancellationToken cancellationToken)
    {
        _uncommittedCategories.Add(category);
        return Task.CompletedTask;
    }

    Task ICategoryRepository.Remove(Category category, CancellationToken cancellationToken)
    {
        _categories.Remove(category);
        _removedCategories.Add(category);
        return Task.CompletedTask;
    }

    // ---- IUnitRepository ---------------------------------------------------

    Task<Unit?> IUnitRepository.FindById(long id, CancellationToken cancellationToken)
        => Task.FromResult(_units.FirstOrDefault(unit => unit.Id == id));

    Task<Unit?> IUnitRepository.FindByCode(string code, CancellationToken cancellationToken)
        => Task.FromResult(_units.FirstOrDefault(unit =>
            string.Equals(unit.Code, code, StringComparison.OrdinalIgnoreCase)));

    Task<IReadOnlyList<Unit>> IUnitRepository.List(bool includeInactive, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Unit>>([.. _units.Where(unit => includeInactive || unit.IsActive)]);

    // ---- IUnitAliasRepository ----------------------------------------------

    Task<IReadOnlyList<UnitAlias>> IUnitAliasRepository.List(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<UnitAlias>>([.. _unitAliases.OrderBy(alias => alias.Alias, StringComparer.Ordinal)]);

    public Task<UnitAlias?> FindByAlias(string alias, CancellationToken cancellationToken = default)
        => Task.FromResult(_unitAliases.FirstOrDefault(existing => existing.Alias == alias));

    Task IUnitAliasRepository.Add(UnitAlias alias, CancellationToken cancellationToken)
    {
        _uncommittedUnitAliases.Add(alias);
        return Task.CompletedTask;
    }

    Task IUnitAliasRepository.Remove(UnitAlias alias, CancellationToken cancellationToken)
    {
        _unitAliases.Remove(alias);
        return Task.CompletedTask;
    }

    // ---- IMerchantRepository -----------------------------------------------

    Task<Merchant?> IMerchantRepository.FindById(long id, CancellationToken cancellationToken)
        => Task.FromResult(_merchants.FirstOrDefault(merchant => merchant.Id == id));

    public Task<Merchant?> FindByTaxId(string taxId, CancellationToken cancellationToken = default)
        => Task.FromResult(_merchants.FirstOrDefault(merchant =>
            merchant.TaxId is not null && string.Equals(merchant.TaxId, taxId, StringComparison.Ordinal)));

    public Task<Merchant?> FindByName(string name, CancellationToken cancellationToken = default)
        => Task.FromResult(_merchants.FirstOrDefault(merchant =>
            string.Equals(merchant.Name, name, StringComparison.OrdinalIgnoreCase)));

    Task<IReadOnlyList<Merchant>> IMerchantRepository.List(
        bool includeInactive,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Merchant>>([.. _merchants.Where(merchant => includeInactive || merchant.IsActive)]);

    public Task<IReadOnlyList<MerchantMatch>> Search(string term, CancellationToken cancellationToken = default)
    {
        var matches = _merchants
            .Where(merchant => merchant.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Select(merchant => new MerchantMatch(merchant, merchant.Name))
            .ToList();

        matches.AddRange(_purchases
            .Where(purchase => purchase.MerchantId is null
                && purchase.MerchantRaw is not null
                && purchase.MerchantRaw.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Select(purchase => new MerchantMatch(null, purchase.MerchantRaw!, purchase.Id)));

        return Task.FromResult<IReadOnlyList<MerchantMatch>>(matches);
    }

    Task<IReadOnlyList<Merchant>> IMerchantRepository.ActiveChildrenOf(
        long merchantId,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Merchant>>([.. _merchants.Where(merchant => merchant.Parent?.Id == merchantId && merchant.IsActive)]);

    Task IMerchantRepository.Add(Merchant merchant, CancellationToken cancellationToken)
    {
        _uncommittedMerchants.Add(merchant);
        return Task.CompletedTask;
    }

    // ---- IReceiptImageStore ------------------------------------------------

    /// <summary>
    /// Content-addressed like the real store, so identical bytes are one file here too and the
    /// deduplication a use case relies on is the deduplication it will meet (D11).
    /// </summary>
    public Task<StoredReceiptFile> Save(byte[] content, CancellationToken cancellationToken = default)
    {
        string contentType = ContentTypeOf(content);
        string storageKey = Convert.ToHexStringLower(SHA256.HashData(content));

        _files[storageKey] = content;

        return Task.FromResult(new StoredReceiptFile(storageKey, contentType, content.LongLength));
    }

    public Task<byte[]?> Read(string storageKey, CancellationToken cancellationToken = default)
        => Task.FromResult(_files.GetValueOrDefault(storageKey));

    public Task Delete(string storageKey, CancellationToken cancellationToken = default)
    {
        if (UndeletableFiles.Contains(storageKey))
        {
            throw new IOException($"The file '{storageKey}' could not be deleted.");
        }

        _files.Remove(storageKey);
        return Task.CompletedTask;
    }

    // ---- IExtractionCandidateStore ----------------------------------------

    public Task<ExtractionStepResult?> FindLatest(long purchaseId, CancellationToken cancellationToken = default)
        => Task.FromResult(_results.GetValueOrDefault(purchaseId));

    public Task Replace(long purchaseId, ExtractionStepResult result, CancellationToken cancellationToken = default)
    {
        _results[purchaseId] = result;
        return Task.CompletedTask;
    }

    public Task Discard(long purchaseId, CancellationToken cancellationToken = default)
    {
        _results.Remove(purchaseId);
        return Task.CompletedTask;
    }

    // ---- ITemporaryReceiptStore ---------------------------------------------

    Task<TemporaryCapture> ITemporaryReceiptStore.Save(int ownerId, byte[] content, CancellationToken cancellationToken)
    {
        var key = Guid.NewGuid();
        _tempFiles[key] = (ownerId, content, DateTimeOffset.UtcNow);

        return Task.FromResult(new TemporaryCapture(key, ContentTypeOf(content)));
    }

    /// <summary>Another owner's capture is absent, as the real store's per-owner directory makes it.</summary>
    public Task<byte[]?> Read(int ownerId, Guid key, CancellationToken cancellationToken = default)
        => Task.FromResult(_tempFiles.TryGetValue(key, out var stored) && stored.OwnerId == ownerId ? stored.Content : null);

    public Task Delete(int ownerId, Guid key, CancellationToken cancellationToken = default)
    {
        if (_tempFiles.TryGetValue(key, out var stored) && stored.OwnerId == ownerId)
        {
            _tempFiles.Remove(key);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StaleCapture>> ListOlderThan(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<StaleCapture>>([.. _tempFiles
            .Where(entry => entry.Value.WrittenAt < cutoff)
            .Select(entry => new StaleCapture(entry.Value.OwnerId, entry.Key))]);

    /// <summary>
    /// Stands in for detection from content (7.2), which belongs to the storage adapter. The fake
    /// reads magic bytes rather than a declared type, so nothing above it can come to depend on a
    /// declared type the real adapter ignores.
    /// </summary>
    private static string ContentTypeOf(byte[] content)
        => content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8
            ? "image/jpeg"
            : "application/octet-stream";
}
