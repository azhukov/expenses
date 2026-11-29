using System.Net;
using System.Net.Http.Json;
using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Application.Services;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Expenses.Integration.Tests.Embedding;

/// <summary>
/// The embedding sweep's single pass, <see cref="ISearchIndex.Refresh"/>, over the real model and a
/// database of its own (D5 of add-semantic-expense-search). Scenarios from ledger-search:
/// "Two spellings form one group" (one key, stored text unchanged), "A new line becomes searchable by
/// meaning", and "A purchase is recorded while meaning search is unavailable". Also the sweep's own
/// contract: every source is embedded, a second pass embeds nothing, a renamed category is embedded
/// again, and rows for another model are replaced.
/// </summary>
/// <remarks>
/// "A purchase is recorded while meaning search is unavailable" passed before any of this existed,
/// since recording never touched embedding. It stays as the guard that keeps it that way.
/// </remarks>
[Collection(PostgresCollection.Name)]
public sealed class SearchIndexTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_occurred = new(2039, 3, 4, 10, 0, 0, DateTimeKind.Unspecified);

    private static int s_sequence;

    private string _connection = null!;

    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        _connection = await postgres.ProvisionAnother($"search_index_{Guid.NewGuid():N}"[..30]);
        _services = postgres.Services(($"ConnectionStrings:{Expenses.Infrastructure.ExpensesInfrastructure.ConnectionName}", _connection));
        await _services.PrepareExpensesDatabase(applyMigrations: true);
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Theory]
    [InlineData("  Kafa  Barcaffe 200g ", "kafa barcaffe 200g")]
    [InlineData("KAFA BARCAFFE 200G", "kafa barcaffe 200g")]
    [InlineData("ČOKOLADA S KAFOM", "cokolada s kafom")]
    [InlineData("Đumbir čaj", "dumbir caj")]
    [InlineData("MLIJEKO\t2.8%\n1L", "mlijeko 2.8% 1l")]
    public async Task The_normalised_key_ignores_case_accents_and_spacing(string text, string key)
    {
        await using var connection = new NpgsqlConnection(_connection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select search_key(@text)", connection);
        command.Parameters.AddWithValue("text", text);

        Assert.Equal(key, await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Two_spellings_are_embedded_once_and_each_line_keeps_its_own_text()
    {
        await Record("Kafa  Barcaffe 200g");
        await Record("KAFA BARCAFFE 200G");

        await Refresh();

        Assert.Equal(1, await Count("select count(*) from text_embeddings where text_key = 'kafa barcaffe 200g'"));
        using var scope = _services.CreateScope();
        var descriptions = await scope.ServiceProvider.GetRequiredService<ExpensesDbContext>().Purchases
            .SelectMany(purchase => purchase.Expenses)
            .Select(expense => expense.Description)
            .ToListAsync();
        Assert.Contains("Kafa  Barcaffe 200g", descriptions);
        Assert.Contains("KAFA BARCAFFE 200G", descriptions);
    }

    [Fact]
    public async Task A_new_line_becomes_searchable_by_meaning()
    {
        await Record("MLIJEKO 2.8% 1L");

        await Refresh();

        var embedder = _services.GetRequiredService<IEmbedder>();
        var stored = await Vector("mlijeko 2.8% 1l", embedder.Model);
        var expected = Assert.Single(await embedder.EmbedDocuments(["mlijeko 2.8% 1l"]));
        Assert.True(
            stored.Zip(expected, (a, b) => Math.Abs(a - b)).Max() <= 1e-4,
            "The stored vector is not the passage embedding of the normalised key.");
    }

    [Fact]
    public async Task Every_source_is_embedded()
    {
        await Record("Espresso", merchant: "Apoteka BENU", taxId: "02000001");
        await Record("Voda Rada 1,5L", merchant: "MONTEFARM APOTEKA 12");

        await Refresh();

        var keys = await Keys();
        Assert.Contains("espresso", keys);
        Assert.Contains("apoteka benu", keys);
        Assert.Contains("montefarm apoteka 12", keys);
        Assert.Contains(keys, key => key.StartsWith("dairy and eggs (groceries): mlijeko", StringComparison.Ordinal));
        Assert.Contains(keys, key => key.StartsWith("groceries: namirnice", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_second_pass_embeds_nothing()
    {
        await Record("Hljeb bijeli 500g");
        Assert.True(await Refresh() > 0);

        Assert.Equal(0, await Refresh());
    }

    [Fact]
    public async Task A_renamed_category_is_embedded_again()
    {
        await Refresh();

        using (var scope = _services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<CategoryService>().Rename("DAIRY", "Milk products");
        }

        Assert.True(await Refresh() > 0);
        Assert.Contains(await Keys(), key => key.StartsWith("milk products (groceries): mlijeko", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rows_for_another_model_are_replaced()
    {
        await Record("Pivo Nikšićko 0,5L");
        await Execute("""
            insert into text_embeddings (text_key, model, embedding, embedded_at)
            select 'pivo niksicko 0,5l', 'retired-model', array_fill(0.05::real, array[384])::vector, now()
            """);

        await Refresh();

        Assert.Equal(0, await Count("select count(*) from text_embeddings where model = 'retired-model'"));
        Assert.Equal(1, await Count("select count(*) from text_embeddings where text_key = 'pivo niksicko 0,5l'"));
    }

    [Fact]
    public async Task Nothing_is_embedded_while_the_model_is_unavailable()
    {
        await Record("Smoki 150g");
        await using var unavailable = postgres.Services(
            ($"ConnectionStrings:{Expenses.Infrastructure.ExpensesInfrastructure.ConnectionName}", _connection),
            ("Embedding:ModelPath", Path.Combine(Path.GetTempPath(), $"no-model-{Guid.NewGuid():N}")));

        Assert.Equal(0, await unavailable.GetRequiredService<ISearchIndex>().Refresh());
        Assert.Equal(0, await Count("select count(*) from text_embeddings"));
    }

    [Fact]
    public async Task A_purchase_is_recorded_while_meaning_search_is_unavailable()
    {
        await using var api = new ExpensesApi(
            _connection,
            ("Embedding:ModelPath", Path.Combine(Path.GetTempPath(), $"no-model-{Guid.NewGuid():N}")));
        using var http = api.CreateClient();

        var response = await http.PostAsJsonAsync("/purchases", new
        {
            occurredAt = Next(),
            amount = 1.10m,
            expenses = new[] { new { description = "Mlijeko 1L", amount = 1.10m, unitCode = "PCS" } },
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task The_api_host_embeds_a_new_line_without_being_asked()
    {
        await using var api = new ExpensesApi(
            _connection,
            ("Embedding:ModelPath", EmbeddingModel.Directory),
            ("Embedding:Sweep:Interval", "00:00:01"));
        using var http = api.CreateClient();

        var response = await http.PostAsJsonAsync("/purchases", new
        {
            occurredAt = Next(),
            amount = 2.40m,
            expenses = new[] { new { description = "Jogurt Imlek 1L", amount = 2.40m, unitCode = "PCS" } },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await Count("select count(*) from text_embeddings where text_key = 'jogurt imlek 1l'") == 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "No sweep embedded the new line within 30 seconds.");
            await Task.Delay(250);
        }
    }

    private static DateTime Next() => s_occurred.AddMinutes(Interlocked.Increment(ref s_sequence));

    private async Task Record(string description, string? merchant = null, string? taxId = null)
    {
        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PurchaseService>().Record(
            Next(),
            1.00m,
            [new ExpenseCommand(description, 1.00m, UnitCode: "PCS")],
            merchant is null ? null : new MerchantCommand(merchant, taxId));
    }

    private Task<int> Refresh() => _services.GetRequiredService<ISearchIndex>().Refresh();

    private async Task<List<string>> Keys()
    {
        await using var connection = new NpgsqlConnection(_connection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select text_key from text_embeddings", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var keys = new List<string>();
        while (await reader.ReadAsync())
        {
            keys.Add(reader.GetString(0));
        }

        return keys;
    }

    private async Task<float[]> Vector(string key, string model)
    {
        await using var connection = new NpgsqlConnection(_connection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "select embedding::real[] from text_embeddings where text_key = @key and model = @model",
            connection);
        command.Parameters.AddWithValue("key", key);
        command.Parameters.AddWithValue("model", model);

        return Assert.IsType<float[]>(await command.ExecuteScalarAsync());
    }

    private async Task<long> Count(string sql)
    {
        await using var connection = new NpgsqlConnection(_connection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(_connection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
