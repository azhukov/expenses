namespace Expenses.Application.Interfaces;

/// <summary>
/// Turns text into vectors whose cosine similarity reflects meaning (D3 of
/// add-semantic-expense-search). Queries and stored text are embedded differently by some models,
/// so the caller says which side a text is on and never how that difference is made. Every vector
/// is unit length, so cosine similarity is a dot product.
/// </summary>
public interface IEmbedder
{
    /// <summary>
    /// Which function produced a vector: model, revision, quantisation and runtime. Vectors are
    /// stored against it, and a vector for any other identity is treated as missing (D5).
    /// </summary>
    string Model { get; }

    /// <summary>
    /// False when the model could not be loaded. That is an ordinary state rather than a failure:
    /// searching then matches by spelling alone, and nothing is embedded.
    /// </summary>
    bool IsAvailable { get; }

    /// <summary>Embeds search terms. Throws <see cref="InvalidOperationException"/> when unavailable.</summary>
    Task<IReadOnlyList<float[]>> EmbedQueries(IReadOnlyList<string> texts, CancellationToken cancellationToken = default);

    /// <summary>Embeds stored text. Throws <see cref="InvalidOperationException"/> when unavailable.</summary>
    Task<IReadOnlyList<float[]>> EmbedDocuments(IReadOnlyList<string> texts, CancellationToken cancellationToken = default);
}
