namespace Expenses.Application.Interfaces;

/// <summary>
/// What makes recorded text searchable by meaning (D5 of add-semantic-expense-search). Recording never
/// calls it: a background sweep does, and that is the whole relationship between writing to the ledger
/// and searching it.
/// </summary>
public interface ISearchIndex
{
    /// <summary>
    /// Embeds every normalised text from expense descriptions, merchant names, verbatim merchant text
    /// and category documents that has no vector for the current model, then removes vectors for any
    /// other model once nothing is missing. Returns how many texts it embedded: zero when nothing was
    /// missing, and zero when the embedder is unavailable, which is not a failure.
    /// </summary>
    Task<int> Refresh(CancellationToken cancellationToken = default);
}
