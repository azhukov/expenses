using Expenses.Application.Interfaces;
using Expenses.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Expenses.Infrastructure.Search;

/// <summary>
/// A search term as every hybrid search uses it (D2, D7 of add-semantic-expense-search): keyed by
/// <c>search_key</c> exactly as stored text is, and that key embedded on the query side, so a query
/// and a line spelled alike meet on the same vector. <see cref="Vector"/> is null when the embedder
/// is unavailable, which leaves every search ranking by spelling alone.
/// </summary>
internal sealed record SearchQuery(string Key, float[]? Vector, string Model)
{
    public static async Task<SearchQuery> Prepare(
        ExpensesDbContext context,
        IEmbedder embedder,
        string text,
        CancellationToken cancellationToken)
    {
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);
        string key;
        try
        {
            await using var command = new NpgsqlCommand("select search_key(@text)", connection);
            command.Parameters.AddWithValue("text", text);
            key = (string)(await command.ExecuteScalarAsync(cancellationToken))!;
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }

        float[]? vector = embedder.IsAvailable
            ? (await embedder.EmbedQueries([key], cancellationToken))[0]
            : null;

        return new SearchQuery(key, vector, embedder.Model);
    }

    /// <summary><c>@query_key</c>, <c>@vector</c> (typed, so a null still binds) and <c>@model</c>.</summary>
    public IEnumerable<NpgsqlParameter> Parameters()
    {
        yield return new NpgsqlParameter("query_key", Key);
        yield return new NpgsqlParameter("vector", NpgsqlDbType.Array | NpgsqlDbType.Real)
        {
            Value = Vector is null ? DBNull.Value : Vector,
        };
        yield return new NpgsqlParameter("model", Model);
    }
}
