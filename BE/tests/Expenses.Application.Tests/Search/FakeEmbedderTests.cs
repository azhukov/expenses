using Expenses.Application.Tests.Fakes;

namespace Expenses.Application.Tests.Search;

/// <summary>
/// The stand-in for the real model in use-case tests (D3 of add-semantic-expense-search). It does not
/// understand anything. It only has to make "shares words" mean "is near", deterministically, so that
/// ranking tests can say which group should come first without loading a model.
/// </summary>
public sealed class FakeEmbedderTests
{
    [Fact]
    public async Task Texts_sharing_words_are_nearer_than_texts_sharing_none()
    {
        var embedder = new FakeEmbedder();

        var query = Assert.Single(await embedder.EmbedQueries(["kafa barcaffe"]));
        var vectors = await embedder.EmbedDocuments(["kafa barcaffe 200g", "kafa nescafe", "mlijeko 1l"]);

        var scores = vectors.Select(vector => FakeEmbedder.Cosine(query, vector)).ToArray();
        Assert.True(scores[0] > scores[1], $"{scores[0]} should exceed {scores[1]}");
        Assert.True(scores[1] > scores[2], $"{scores[1]} should exceed {scores[2]}");
    }

    [Fact]
    public async Task The_same_text_always_gives_the_same_unit_vector()
    {
        var first = Assert.Single(await new FakeEmbedder().EmbedDocuments(["espresso"]));
        var second = Assert.Single(await new FakeEmbedder().EmbedDocuments(["espresso"]));

        Assert.Equal(first, second);
        Assert.Equal(1.0, FakeEmbedder.Cosine(first, first), 6);
    }

    [Fact]
    public async Task An_unavailable_fake_refuses_to_embed()
    {
        var embedder = new FakeEmbedder { IsAvailable = false };

        await Assert.ThrowsAsync<InvalidOperationException>(() => embedder.EmbedDocuments(["espresso"]));
    }
}
