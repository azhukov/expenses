namespace Expenses.Application.Dtos;

/// <summary>
/// Expenses sharing one description, ignoring case, accents and spacing (D8 of
/// add-semantic-expense-search). <see cref="Description"/> is the spelling recorded most often.
/// <see cref="Score"/> is the cosine similarity to the query, meaningful only against the other
/// groups in the same answer, and null when the text could not be compared by meaning, because the
/// model is unavailable or the sweep has not reached it yet. <see cref="MatchedText"/> says whether
/// the group also matched by spelling. Counts, total and dates cover only the requested range.
/// </summary>
public sealed record ExpenseGroupView(
    string Description,
    double? Score,
    bool MatchedText,
    int LineCount,
    decimal Total,
    IReadOnlyList<string> CategoryCodes,
    DateOnly FirstDate,
    DateOnly LastDate);
