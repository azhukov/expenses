namespace Expenses.Application.Dtos;

/// <summary>
/// A category near a query. Synonyms count towards the match but are never returned (reference-data).
/// <see cref="Score"/> is as on <see cref="ExpenseGroupView"/>: comparable only within one answer.
/// </summary>
public sealed record CategoryMatchView(string Code, string Name, string? ParentCode, double? Score);
