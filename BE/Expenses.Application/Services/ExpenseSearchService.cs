using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;

namespace Expenses.Application.Services;

/// <summary>
/// Search by meaning over the ledger (ledger-search in add-semantic-expense-search). Results are
/// ranked candidates and never a cutoff the backend chose: the caller, normally an assistant, judges
/// which ones answer its question (D7, D8). Every rule here is validation; the ranking is the port's.
/// </summary>
public sealed class ExpenseSearchService(ILedgerSearch search, LedgerReaches reaches)
{
    public const int DefaultLimit = 20;

    public const int MaxLimit = 100;

    /// <summary>How many categories a category search returns. The taxonomy is a few dozen rows.</summary>
    public const int CategoryLimit = 10;

    /// <summary>
    /// Groups of expenses sharing a description, most relevant first: at most
    /// <paramref name="limit"/> (default <see cref="DefaultLimit"/>, 1 to <see cref="MaxLimit"/>),
    /// with counts, totals and dates over the inclusive range only. Rejects an empty query, a limit
    /// out of bounds and an inverted range. Covers the caller's own lines, or their family's when
    /// <paramref name="scope"/> asks (add-families D3).
    /// </summary>
    public async Task<IReadOnlyList<ExpenseGroupView>> SearchGroups(
        string query,
        DateOnly? from = null,
        DateOnly? to = null,
        int? limit = null,
        LedgerScope scope = LedgerScope.Mine,
        CancellationToken cancellationToken = default)
    {
        string trimmed = RequireQuery(query);
        int resolvedLimit = limit ?? DefaultLimit;

        if (resolvedLimit is < 1 or > MaxLimit)
        {
            throw ExpensesException.For(
                ApplicationErrors.SearchLimitInvalid,
                $"A search returns between 1 and {MaxLimit} groups.",
                ("limit", resolvedLimit));
        }

        RejectInvertedRange(from, to);

        return await search.Groups(await reaches.For(scope, cancellationToken), trimmed, from, to, resolvedLimit, cancellationToken);
    }

    /// <summary>
    /// The lines behind the given description texts, matched ignoring case, accents and spacing,
    /// within the inclusive range. Rejects a request naming no text and an inverted range. Covers the
    /// caller's own lines, or their family's when <paramref name="scope"/> asks.
    /// </summary>
    public async Task<IReadOnlyList<ExpenseLineView>> Lines(
        IReadOnlyList<string>? texts,
        DateOnly? from = null,
        DateOnly? to = null,
        LedgerScope scope = LedgerScope.Mine,
        CancellationToken cancellationToken = default)
    {
        string[] named = [.. (texts ?? []).Where(text => !string.IsNullOrWhiteSpace(text))];

        if (named.Length == 0)
        {
            throw ExpensesException.For(
                ApplicationErrors.SearchTextsRequired,
                "Name at least one description text to retrieve its lines.",
                ("texts", texts));
        }

        RejectInvertedRange(from, to);

        return await search.Lines(await reaches.For(scope, cancellationToken), named, from, to, cancellationToken);
    }

    /// <summary>
    /// The categories nearest a query, most relevant first, synonyms counting towards the match;
    /// inactive ones only when asked for. Rejects an empty query.
    /// </summary>
    public Task<IReadOnlyList<CategoryMatchView>> SearchCategories(
        string query,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
        => search.Categories(RequireQuery(query), includeInactive, CategoryLimit, cancellationToken);

    private static string RequireQuery(string query)
        => string.IsNullOrWhiteSpace(query)
            ? throw ExpensesException.For(
                ApplicationErrors.SearchQueryRequired,
                "A search needs a query: say what to look for.",
                ("query", query))
            : query.Trim();

    private static void RejectInvertedRange(DateOnly? from, DateOnly? to)
    {
        if (from is { } lower && to is { } upper && upper < lower)
        {
            throw ExpensesException.For(
                ApplicationErrors.SearchRangeInvalid,
                "The end of the range falls before its start.",
                ("from", lower),
                ("to", upper));
        }
    }
}
