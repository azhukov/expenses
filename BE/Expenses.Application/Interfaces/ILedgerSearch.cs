using Expenses.Application.Dtos;

namespace Expenses.Application.Interfaces;

/// <summary>
/// Finds recorded text by meaning and by spelling at once (D7 of add-semantic-expense-search). The
/// implementation normalises and embeds the query itself, so the query and the stored text pass
/// through the one definition of a normalised text (D2). When the embedder is unavailable it ranks by
/// spelling alone and says nothing about it: that is a degraded answer, not a failure.
/// </summary>
public interface ILedgerSearch
{
    /// <summary>
    /// Groups of expenses sharing one normalised description, most relevant first, at most
    /// <paramref name="limit"/> of them. The inclusive date range filters lines before grouping, so
    /// counts, totals and dates cover only the range (D8).
    /// </summary>
    Task<IReadOnlyList<ExpenseGroupView>> Groups(
        string query,
        DateOnly? from,
        DateOnly? to,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The lines whose description has the same normalised key as any of <paramref name="texts"/>,
    /// within the inclusive date range, oldest first.
    /// </summary>
    Task<IReadOnlyList<ExpenseLineView>> Lines(
        IReadOnlyList<string> texts,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The categories whose document (D6) is nearest the query, most relevant first, at most
    /// <paramref name="limit"/> of them; inactive ones only when asked for.
    /// </summary>
    Task<IReadOnlyList<CategoryMatchView>> Categories(
        string query,
        bool includeInactive,
        int limit,
        CancellationToken cancellationToken = default);
}
