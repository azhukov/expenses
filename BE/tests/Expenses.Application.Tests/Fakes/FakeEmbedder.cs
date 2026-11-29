using System.Security.Cryptography;
using System.Text;
using Expenses.Application.Interfaces;

namespace Expenses.Application.Tests.Fakes;

/// <summary>
/// A deterministic stand-in for the model. Each word maps to a fixed pseudo-random direction,
/// seeded from its hash, and a text is the normalised sum of its words. So texts that share words
/// are near and texts that share none are close to orthogonal. That is the whole contract a use-case
/// test needs, and it makes no claim to understand "coffee" as <c>kafa</c>: that is the real model's
/// job, tested against the real model.
/// </summary>
internal sealed class FakeEmbedder : IEmbedder
{
    private const int Dimensions = 64;

    public string Model { get; init; } = "fake-embedder@1";

    public bool IsAvailable { get; init; } = true;

    public static double Cosine(float[] left, float[] right)
        => left.Zip(right, (a, b) => (double)a * b).Sum();

    public Task<IReadOnlyList<float[]>> EmbedQueries(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
        => Embed(texts);

    public Task<IReadOnlyList<float[]>> EmbedDocuments(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
        => Embed(texts);

    private static float[] Word(string word)
    {
        var seed = BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(word)));
        var random = new Random(seed);

        return [.. Enumerable.Range(0, Dimensions).Select(_ => (float)((random.NextDouble() * 2) - 1))];
    }

    private static float[] Text(string text)
    {
        var sum = new float[Dimensions];
        foreach (var word in text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var vector = Word(word);
            for (var i = 0; i < Dimensions; i++)
            {
                sum[i] += vector[i];
            }
        }

        var norm = (float)Math.Sqrt(sum.Sum(value => (double)value * value));

        return norm == 0 ? sum : [.. sum.Select(value => value / norm)];
    }

    private Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts)
        => IsAvailable
            ? Task.FromResult<IReadOnlyList<float[]>>([.. texts.Select(Text)])
            : throw new InvalidOperationException("The fake embedder was configured as unavailable.");
}
