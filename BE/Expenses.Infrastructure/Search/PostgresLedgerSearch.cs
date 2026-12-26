using System.Data.Common;
using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Expenses.Infrastructure.Search;

/// <summary>
/// Hybrid search over <c>text_embeddings</c> and trigram matching, fused by reciprocal rank (D7 of
/// add-semantic-expense-search). Each search ranks two candidate lists over the same keys, nearest by
/// cosine and nearest by spelling, and orders their union by <c>1/(60 + rank)</c> summed over the
/// lists a key appears in. The reported score is the cosine similarity, because the RRF number means
/// nothing to a reader. Without a query vector the cosine list is empty and spelling ranks alone.
/// </summary>
internal sealed class PostgresLedgerSearch(ExpensesDbContext context, IEmbedder embedder) : ILedgerSearch
{
    /// <summary>
    /// Ranked text candidates for <c>@query_key</c> over a CTE <c>candidates(text_key)</c>: a substring
    /// of the key, or a close trigram match against one of its words, which is what tolerates the
    /// character-level noise of receipt text (D14).
    /// </summary>
    private const string TextRanked = """
        text_ranked as (
            select text_key, row_number() over (
                order by (strpos(text_key, @query_key) > 0) desc, word_similarity(@query_key, text_key) desc, text_key) as rank
            from candidates
            where strpos(text_key, @query_key) > 0 or @query_key <% text_key
            order by rank
            limit @candidates
        )
        """;

    /// <summary>Ranked cosine candidates over the same CTE, for the current model only.</summary>
    private const string VectorRanked = """
        vector_ranked as (
            select candidates.text_key, row_number() over (order by stored.embedding <=> @vector::vector, candidates.text_key) as rank
            from candidates
            join text_embeddings stored on stored.text_key = candidates.text_key and stored.model = @model
            where @vector::real[] is not null
            order by rank
            limit @candidates
        )
        """;

    // 60 is the RRF constant from the original paper; it damps the weight of the very top ranks.
    private const string Fused = """
        fused as (
            select coalesce(v.text_key, t.text_key) as text_key,
                   t.text_key is not null as matched_text,
                   coalesce(1.0 / (60 + v.rank), 0) + coalesce(1.0 / (60 + t.rank), 0) as rrf
            from vector_ranked v
            full join text_ranked t on t.text_key = v.text_key
        )
        """;

    private const string Score = """
        case when @vector::real[] is null then null
             else 1 - (scored.embedding <=> @vector::vector) end
        """;

    public async Task<IReadOnlyList<ExpenseGroupView>> Groups(
        LedgerReach reach,
        string query,
        DateOnly? from,
        DateOnly? to,
        int limit,
        CancellationToken cancellationToken = default)
    {
        // The range filters lines before anything is grouped or ranked, so a group's numbers are the
        // range's numbers and a product bought only outside it is not a candidate at all (D8).
        string sql = $"""
            with lines as (
                select search_key(e.description) as text_key, e.description, e.amount, c.code as category_code,
                       p.occurred_at
                from expenses e
                join purchases p on p.id = e.purchase_id
                left join categories c on c.id = e.category_id
                where p.user_id = any(@users)
                  and (@from::date is null or p.occurred_at >= @from::date)
                  and (@to::date is null or p.occurred_at < @to::date + 1)
            ),
            candidates as (select distinct text_key from lines where text_key <> ''),
            {VectorRanked},
            {TextRanked},
            {Fused}
            select (select l.description from lines l where l.text_key = f.text_key
                    group by l.description order by count(*) desc, l.description limit 1),
                   {Score},
                   f.matched_text,
                   count(*)::int,
                   sum(l.amount),
                   coalesce(array_agg(distinct l.category_code) filter (where l.category_code is not null), array[]::varchar[]),
                   min(l.occurred_at)::date,
                   max(l.occurred_at)::date
            from fused f
            join lines l on l.text_key = f.text_key
            left join text_embeddings scored on scored.text_key = f.text_key and scored.model = @model
            group by f.text_key, f.matched_text, f.rrf, scored.embedding
            order by f.rrf desc, f.text_key
            limit @limit
            """;

        // Whose they are filters lines first, like the range: a line out of reach is never a candidate,
        // so it cannot add to a group's count or total, nor make a group exist (add-users D5).
        var parameters = await Prepare(query, limit, from, to, cancellationToken);
        parameters.Add(Users(reach));

        return await Query(
            sql,
            parameters,
            reader => new ExpenseGroupView(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetDouble(1),
                reader.GetBoolean(2),
                reader.GetInt32(3),
                reader.GetDecimal(4),
                reader.GetFieldValue<string[]>(5),
                reader.GetFieldValue<DateOnly>(6),
                reader.GetFieldValue<DateOnly>(7)),
            cancellationToken);
    }

    public async Task<IReadOnlyList<ExpenseLineView>> Lines(
        LedgerReach reach,
        IReadOnlyList<string> texts,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            select p.id, p.occurred_at, coalesce(m.name, p.merchant_raw), e.description, e.amount, e.quantity,
                   u.code, c.code, p.user_id
            from expenses e
            join purchases p on p.id = e.purchase_id
            left join merchants m on m.id = p.merchant_id
            left join units u on u.id = e.unit_id
            left join categories c on c.id = e.category_id
            where p.user_id = any(@users)
              and search_key(e.description) in (select search_key(text) from unnest(@texts) text)
              and (@from::date is null or p.occurred_at >= @from::date)
              and (@to::date is null or p.occurred_at < @to::date + 1)
            order by p.occurred_at, e.id
            """;

        NpgsqlParameter[] parameters =
        [
            Users(reach),
            new("texts", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = texts.ToArray() },
            Date("from", from),
            Date("to", to),
        ];

        return await Query(
            sql,
            parameters,
            reader => new ExpenseLineView(
                reader.GetInt64(0),
                reader.GetDateTime(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.GetDecimal(4),
                reader.GetDecimal(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7))
            {
                RecordedBy = reach.EmailOf(reader.GetInt32(8)),
                IsMine = reach.IsMine(reader.GetInt32(8)),
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<CategoryMatchView>> Categories(
        string query,
        bool includeInactive,
        int limit,
        CancellationToken cancellationToken = default)
    {
        // A category is matched through its document, name, parent and synonyms together (D6), and
        // two categories never share a document, so the key identifies the category.
        string sql = $"""
            with documents as (
                select c.code, c.name, p.code as parent_code, search_key({SearchSql.CategoryDocument}) as text_key
                from categories c
                left join categories p on p.id = c.parent_id
                where @include_inactive or c.is_active
            ),
            candidates as (select distinct text_key from documents),
            {VectorRanked},
            {TextRanked},
            {Fused}
            select d.code, d.name, d.parent_code, {Score}
            from fused f
            join documents d on d.text_key = f.text_key
            left join text_embeddings scored on scored.text_key = f.text_key and scored.model = @model
            order by f.rrf desc, d.code
            limit @limit
            """;

        var parameters = await Prepare(query, limit, from: null, to: null, cancellationToken);
        parameters.Add(new NpgsqlParameter("include_inactive", includeInactive));

        return await Query(
            sql,
            parameters,
            reader => new CategoryMatchView(
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetDouble(3)),
            cancellationToken);
    }

    /// <summary>The users whose lines a search covers (add-families D2).</summary>
    private static NpgsqlParameter Users(LedgerReach reach)
        => new("users", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = reach.UserIds.ToArray() };

    private static NpgsqlParameter Date(string name, DateOnly? value)
        => new(name, NpgsqlDbType.Date) { Value = value is { } date ? date : DBNull.Value };

    /// <summary>The parameters every hybrid search here shares, around the prepared query.</summary>
    private async Task<List<NpgsqlParameter>> Prepare(
        string query,
        int limit,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken)
    {
        var prepared = await SearchQuery.Prepare(context, embedder, query, cancellationToken);

        return
        [
            .. prepared.Parameters(),
            new("limit", limit),

            // Each list offers as many candidates as the answer can hold, so fusion never has fewer to
            // choose from than it returns.
            new("candidates", limit),
            Date("from", from),
            Date("to", to),
        ];
    }

    private async Task<IReadOnlyList<T>> Query<T>(
        string sql,
        IEnumerable<NpgsqlParameter> parameters,
        Func<DbDataReader, T> read,
        CancellationToken cancellationToken)
    {
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddRange(parameters.ToArray());

            var rows = new List<T>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(read(reader));
            }

            return rows;
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }
}
