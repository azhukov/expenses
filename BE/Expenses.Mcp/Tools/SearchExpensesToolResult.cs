using Expenses.Application.Dtos;

namespace Expenses.Mcp.Tools;

/// <summary>
/// What <c>search_expenses</c> answers: <see cref="Groups"/> for a query, or <see cref="Lines"/> for
/// the texts of groups already chosen. Exactly one is set.
/// </summary>
public sealed record SearchExpensesToolResult(
    IReadOnlyList<ExpenseGroupView>? Groups,
    IReadOnlyList<ExpenseLineView>? Lines);
