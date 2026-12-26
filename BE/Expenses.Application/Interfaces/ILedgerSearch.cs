using Expenses.Application.Dtos;

namespace Expenses.Application.Interfaces;

/// <summary>
/// Finds recorded text by meaning and by spelling at once (D7 of add-semantic-expense-search). The
/// implementation normalises and embeds the query itself, so the query and the stored text pass
/// through the one definition of a normalised text (D2). When the embedder is unavailable it ranks by
/// spelling alone and says nothing about it: that is a degraded answer, not a failure.
/// </summary>
/// <remarks>
/// Expense searches see only lines within a <see cref="LedgerReach"/>: whose lines is a predicate in the
/// SQL here, so it is a parameter of each method rather than something an implementation could forget
/// (add-users D5, add-families D2).
/// Category search is not scoped, since categories are shared, and neither are the stored embeddings,
/// a cache keyed by text that is only joined after the lines within reach are chosen (D8).
/// </remarks>
public interface ILedgerSearch
{
    /// <summary>
    /// Groups of expenses sharing one normalised description, most relevant first, at most
    /// <paramref name="limit"/> of them. The inclusive date range filters lines before grouping, so
    /// counts, totals and dates cover only the range (D8).
    /// </summary>
    Task<IReadOnlyList<ExpenseGroupView>> Groups(
        LedgerReach reach,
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
        LedgerReach reach,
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
