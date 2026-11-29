using Expenses.Application.Interfaces;
using Expenses.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Expenses.Infrastructure.Search;

/// <summary>
/// The sweep's single pass over <c>text_embeddings</c> (D5). "Missing for the current model" is the
/// only question it asks, so a first backfill, a model swap and a pass cut short by a crash are all
/// the same case and need no state of their own.
/// </summary>
internal sealed class PostgresSearchIndex(ExpensesDbContext context, IEmbedder embedder) : ISearchIndex
{
    /// <summary>
    /// Texts per round trip. Each batch is written as soon as it is embedded, so a pass that stops
    /// half-way keeps what it did.
    /// </summary>
    private const int BatchSize = 32;

    /// <inheritdoc />
    public async Task<int> Refresh(CancellationToken cancellationToken = default)
    {
        if (!embedder.IsAvailable)
        {
            return 0;
        }

        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var missing = await Missing(connection, cancellationToken);

            foreach (var batch in missing.Chunk(BatchSize))
            {
                var vectors = await embedder.EmbedDocuments(batch, cancellationToken);
                await Upsert(connection, batch, vectors, cancellationToken);
            }

            // Only once nothing is missing for the current model, so a search never loses the old
            // vectors before the new ones are there (D5).
            await using var retire = new NpgsqlCommand("delete from text_embeddings where model <> @model", connection);
            retire.Parameters.AddWithValue("model", embedder.Model);
            await retire.ExecuteNonQueryAsync(cancellationToken);

            return missing.Count;
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private async Task<List<string>> Missing(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"""
            select distinct keyed.text_key
            from (select search_key(source_text) as text_key from ({SearchSql.SourceTexts}) sources) keyed
            where keyed.text_key <> ''
              and not exists (
                  select 1 from text_embeddings stored
                  where stored.text_key = keyed.text_key and stored.model = @model)
            order by keyed.text_key
            """,
            connection);
        command.Parameters.AddWithValue("model", embedder.Model);

        var keys = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            keys.Add(reader.GetString(0));
        }

        return keys;
    }

    private async Task Upsert(
        NpgsqlConnection connection,
        string[] keys,
        IReadOnlyList<float[]> vectors,
        CancellationToken cancellationToken)
    {
        await using var batch = new NpgsqlBatch(connection);
        for (var i = 0; i < keys.Length; i++)
        {
            var command = new NpgsqlBatchCommand("""
                insert into text_embeddings (text_key, model, embedding, embedded_at)
                values (@key, @model, @embedding::vector, now())
                on conflict (text_key, model)
                do update set embedding = excluded.embedding, embedded_at = excluded.embedded_at
                """);
            command.Parameters.AddWithValue("key", keys[i]);
            command.Parameters.AddWithValue("model", embedder.Model);
            command.Parameters.AddWithValue("embedding", vectors[i]);
            batch.BatchCommands.Add(command);
        }

        await batch.ExecuteNonQueryAsync(cancellationToken);
    }
}
