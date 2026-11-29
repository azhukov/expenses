using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;
using Expenses.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Expenses.Infrastructure.Persistence;

/// <summary>
/// Matching is by tax number where present and by name otherwise (D18); searching is accent- and
/// typo-tolerant across both the dictionary and the verbatim text on purchases (D14).
/// </summary>
internal sealed class MerchantRepository(ExpensesDbContext context, IEmbedder embedder) : IMerchantRepository
{
    /// <summary>
    /// How many merchants the meaning list offers. A spelling match is returned whatever its rank,
    /// as before; meaning adds the few nearest and no more, since every merchant is near something.
    /// </summary>
    private const int NearestCount = 10;

    public async Task<Merchant?> FindById(long id, CancellationToken cancellationToken = default)
        => await context.Merchants.FirstOrDefaultAsync(merchant => merchant.Id == id, cancellationToken);

    public async Task<Merchant?> FindByTaxId(string taxId, CancellationToken cancellationToken = default)
        => await context.Merchants.FirstOrDefaultAsync(merchant => merchant.TaxId == taxId, cancellationToken);

    public async Task<Merchant?> FindByName(string name, CancellationToken cancellationToken = default)
        => await context.Merchants.FirstOrDefaultAsync(
            merchant => EF.Functions.ILike(merchant.Name, name),
            cancellationToken);

    public async Task<IReadOnlyList<Merchant>> List(
        bool includeInactive,
        CancellationToken cancellationToken = default)
        => await context.Merchants
            .Where(merchant => includeInactive || merchant.IsActive)
            .OrderBy(merchant => merchant.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MerchantMatch>> Search(
        string term,
        CancellationToken cancellationToken = default)
    {
        // Both sides are stripped of accents, so a name typed without them still finds the merchant
        // it names. Trigram matching tolerates the character-level noise this data has, where
        // stemming would need a language nothing here can reliably detect (D14).
        string pattern = $"%{term}%";

        var dictionary = await context.Merchants
            .Where(merchant => EF.Functions.ILike(
                EF.Functions.Unaccent(merchant.Name),
                EF.Functions.Unaccent(pattern)))
            .OrderBy(merchant => merchant.Name)
            .Select(merchant => new MerchantMatch(merchant, merchant.Name, null))
            .ToListAsync(cancellationToken);

        // An unmatched merchant is exactly the one a user searches for by half-remembered name, so
        // the verbatim text on purchases is searched alongside the dictionary (D9, D14).
        var verbatim = await context.Purchases
            .Where(purchase => purchase.MerchantId == null
                && purchase.MerchantRaw != null
                && EF.Functions.ILike(
                    EF.Functions.Unaccent(purchase.MerchantRaw),
                    EF.Functions.Unaccent(pattern)))
            .OrderByDescending(purchase => purchase.OccurredAt)
            .Select(purchase => new MerchantMatch(null, purchase.MerchantRaw!, purchase.Id))
            .ToListAsync(cancellationToken);

        // Spelling cannot link "pharmacy" to BENU, so the nearest names by meaning join the spelling
        // matches, and the two lists are fused by reciprocal rank (D7 of add-semantic-expense-search).
        var query = await SearchQuery.Prepare(context, embedder, term, cancellationToken);
        var scores = await Scores(query, cancellationToken);
        var spelled = dictionary.Concat(verbatim).ToList();
        var nearest = await Nearest(scores, cancellationToken);

        return [.. Fuse(nearest, spelled)
            .Select(match => match with
            {
                Score = scores.TryGetValue(Identity(match), out var scored) ? scored.Score : null,
            })];
    }

    private static (long? MerchantId, long? PurchaseId) Identity(MerchantMatch match)
        => (match.Merchant?.Id, match.Merchant is null ? match.PurchaseId : null);

    private static IEnumerable<MerchantMatch> Fuse(IReadOnlyList<MerchantMatch> nearest, IReadOnlyList<MerchantMatch> spelled)
    {
        // 60 is the RRF constant from the original paper; ties keep the spelling order.
        var fused = new Dictionary<(long?, long?), (MerchantMatch Match, double Rank, int Order)>();
        foreach (var (list, offset) in new[] { (spelled, 0), (nearest, spelled.Count) })
        {
            for (var rank = 0; rank < list.Count; rank++)
            {
                var key = Identity(list[rank]);
                var weight = 1.0 / (60 + rank + 1);
                fused[key] = fused.TryGetValue(key, out var seen)
                    ? (seen.Match, seen.Rank + weight, seen.Order)
                    : (list[rank], weight, offset + rank);
            }
        }

        return fused.Values
            .OrderByDescending(entry => entry.Rank)
            .ThenBy(entry => entry.Order)
            .Select(entry => entry.Match);
    }

    /// <summary>
    /// Cosine similarity to the term for every dictionary merchant and every unmatched verbatim text
    /// that has a vector for the current model, nearest first. Empty without a query vector.
    /// </summary>
    private async Task<Dictionary<(long?, long?), (string Text, double Score, int Rank)>> Scores(
        SearchQuery query,
        CancellationToken cancellationToken)
    {
        var scores = new Dictionary<(long?, long?), (string, double, int)>();
        if (query.Vector is null)
        {
            return scores;
        }

        const string Sql = """
            select merchant_id, purchase_id, text, 1 - (stored.embedding <=> @vector::vector) as score
            from (
                select m.id as merchant_id, null::bigint as purchase_id, m.name as text from merchants m
                union all
                select null, p.id, p.merchant_raw from purchases p
                where p.merchant_id is null and p.merchant_raw is not null
            ) sources
            join text_embeddings stored on stored.text_key = search_key(sources.text) and stored.model = @model
            order by stored.embedding <=> @vector::vector, merchant_id, purchase_id
            """;

        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = new NpgsqlCommand(Sql, connection);
            command.Parameters.AddRange(query.Parameters().ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                long? merchantId = reader.IsDBNull(0) ? null : reader.GetInt64(0);
                long? purchaseId = reader.IsDBNull(1) ? null : reader.GetInt64(1);
                scores[(merchantId, purchaseId)] = (reader.GetString(2), reader.GetDouble(3), scores.Count);
            }
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }

        return scores;
    }

    /// <summary>The <see cref="NearestCount"/> closest by meaning, as matches, nearest first.</summary>
    private async Task<IReadOnlyList<MerchantMatch>> Nearest(
        Dictionary<(long?, long?), (string Text, double Score, int Rank)> scores,
        CancellationToken cancellationToken)
    {
        var top = scores.OrderBy(entry => entry.Value.Rank).Take(NearestCount).ToList();
        var ids = top.Where(entry => entry.Key.Item1 is not null).Select(entry => entry.Key.Item1!.Value).ToList();
        var merchants = await context.Merchants
            .Where(merchant => ids.Contains(merchant.Id))
            .ToDictionaryAsync(merchant => merchant.Id, cancellationToken);

        return [.. top.Select(entry => entry.Key.Item1 is { } id
            ? new MerchantMatch(merchants[id], entry.Value.Text, null)
            : new MerchantMatch(null, entry.Value.Text, entry.Key.Item2))];
    }

    public async Task<IReadOnlyList<Merchant>> ActiveChildrenOf(
        long merchantId,
        CancellationToken cancellationToken = default)
        => await context.Merchants
            .Where(merchant => merchant.ParentId == merchantId && merchant.IsActive)
            .OrderBy(merchant => merchant.Name)
            .ToListAsync(cancellationToken);

    public async Task Add(Merchant merchant, CancellationToken cancellationToken = default)
        => await context.Merchants.AddAsync(merchant, cancellationToken);
}
