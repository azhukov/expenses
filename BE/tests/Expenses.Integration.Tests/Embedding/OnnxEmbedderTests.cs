using System.Text.Json;
using Expenses.Application.Interfaces;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Integration.Tests.Embedding;

/// <summary>
/// The in-process embedder against the Python reference (D9 of add-semantic-expense-search). The
/// fixture was produced from the same model files by the model's own tokenizer and the same ONNX
/// Runtime release. A wrong token id still yields a plausible unit vector, so nothing short of
/// comparing the numbers would notice. Also the degraded case from ledger-search, "Search degrades to
/// spelling when meaning is unavailable": a host without the model files still starts.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OnnxEmbedderTests(PostgresFixture postgres)
{
    private const double Tolerance = 1e-4;

    private static readonly Lazy<JsonElement[]> s_reference = new(Load);

    // One loaded model for the whole class: loading it is the slow part, and every case here reads the
    // same files. The database is not involved; the fixture only supplies the configuration.
    private static ServiceProvider? s_shared;

    public static TheoryData<string, string, int> Cases()
    {
        var data = new TheoryData<string, string, int>();
        foreach (var (item, index) in Reference().Select((item, index) => (item, index)))
        {
            data.Add(item.GetProperty("side").GetString()!, item.GetProperty("text").GetString()!, index);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task The_embedder_reproduces_the_reference_vector(string side, string text, int index)
    {
        var embedder = Shared().GetRequiredService<IEmbedder>();
        Assert.True(
            embedder.IsAvailable,
            $"No embedding model in {EmbeddingModel.Directory}: run BE/scripts/fetch-embedding-model.sh on it.");

        var vectors = side == "query"
            ? await embedder.EmbedQueries([text])
            : await embedder.EmbedDocuments([text]);

        var expected = Reference()[index].GetProperty("onnx").EnumerateArray().Select(value => value.GetDouble()).ToArray();
        var actual = Assert.Single(vectors);
        Assert.Equal(expected.Length, actual.Length);
        var worst = expected.Zip(actual, (reference, produced) => Math.Abs(reference - produced)).Max();
        Assert.True(worst <= Tolerance, $"'{text}' ({side}) differs from the reference by up to {worst:E2}.");
    }

    [Fact]
    public async Task Texts_embedded_together_match_texts_embedded_alone()
    {
        var embedder = Shared().GetRequiredService<IEmbedder>();
        string[] texts = ["kafa barcaffe 200g", "espresso", "deterdzent ariel 3l"];

        var together = await embedder.EmbedDocuments(texts);

        for (var i = 0; i < texts.Length; i++)
        {
            var alone = Assert.Single(await embedder.EmbedDocuments([texts[i]]));
            var worst = alone.Zip(together[i], (a, b) => Math.Abs(a - b)).Max();
            Assert.True(worst <= Tolerance, $"'{texts[i]}' changes by up to {worst:E2} when batched.");
        }
    }

    [Fact]
    public async Task A_missing_model_leaves_the_embedder_unavailable_rather_than_failing()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"no-embedding-model-{Guid.NewGuid():N}");
        await using var services = postgres.Services(("Embedding:ModelPath", missing));

        var embedder = services.GetRequiredService<IEmbedder>();

        Assert.False(embedder.IsAvailable);
        Assert.False(string.IsNullOrWhiteSpace(embedder.Model));
    }

    [Fact]
    public async Task The_model_identity_names_the_revision_and_the_runtime()
    {
        var model = Shared().GetRequiredService<IEmbedder>().Model;

        Assert.Contains("multilingual-e5-small", model, StringComparison.Ordinal);
        Assert.Contains("614241f6", model, StringComparison.Ordinal);
        Assert.Contains("ort", model, StringComparison.Ordinal);
    }

    private static JsonElement[] Reference() => s_reference.Value;

    private ServiceProvider Shared()
    {
        // xUnit runs a class's tests one at a time, so a plain check is enough.
        s_shared ??= postgres.Services();

        return s_shared;
    }

    private static JsonElement[] Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Embedding", "reference-vectors.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));

        return [.. document.RootElement.GetProperty("cases").EnumerateArray().Select(item => item.Clone())];
    }
}
