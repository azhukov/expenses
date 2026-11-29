namespace Expenses.Infrastructure.Embedding;

internal sealed class EmbeddingOptions
{
    /// <summary>
    /// The directory holding the files listed in MODEL.md. The images set it (D4). Empty or missing
    /// files mean the embedder is unavailable, which is an ordinary state, not a startup failure:
    /// search then matches by spelling alone.
    /// </summary>
    public string ModelPath { get; set; } = string.Empty;
}
