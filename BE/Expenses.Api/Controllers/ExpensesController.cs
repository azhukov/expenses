using Expenses.Application.Dtos;
using Expenses.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Expenses.Api.Controllers;

/// <summary>
/// Expense lines found by meaning and spelling across every purchase (add-semantic-expense-search).
/// Lines are recorded through <c>/purchases</c>; this resource only reads them.
/// </summary>
/// <remarks>
/// Query and texts are nullable so a blank request reaches the use case and is rejected with the same
/// code as over MCP, rather than failing model binding first.
/// </remarks>
[ApiController]
[Produces("application/json")]
[Route("expenses")]
public sealed class ExpensesController : ControllerBase
{
    /// <summary>
    /// Groups expenses sharing a description that match a query, most relevant first, with line count,
    /// total, category codes and first and last dates within the inclusive range. Scores compare groups
    /// only within one response, and no relevance cutoff is applied.
    /// <c>scope=family</c> covers every member's lines instead of only the caller's.
    /// </summary>
    [HttpGet("search")]
    [EndpointName("SearchExpenses")]
    public async Task<ActionResult<IReadOnlyList<ExpenseGroupView>>> Search(
        [FromQuery] string? query,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int? limit,
        [FromQuery] LedgerScope? scope,
        [FromServices] ExpenseSearchService search,
        CancellationToken cancellationToken) => Ok(await search.SearchGroups(
            query ?? string.Empty,
            from,
            to,
            limit,
            scope ?? LedgerScope.Mine,
            cancellationToken));

    /// <summary>
    /// The lines behind one or more description texts, matched ignoring case, accents and spacing,
    /// within the inclusive range, oldest first. Repeat <c>texts</c> for several.
    /// <c>scope=family</c> covers every member's lines instead of only the caller's.
    /// </summary>
    [HttpGet("lines")]
    [EndpointName("ListExpenseLines")]
    public async Task<ActionResult<IReadOnlyList<ExpenseLineView>>> Lines(
        [FromQuery] string[]? texts,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] LedgerScope? scope,
        [FromServices] ExpenseSearchService search,
        CancellationToken cancellationToken) => Ok(await search.Lines(texts, from, to, scope ?? LedgerScope.Mine, cancellationToken));
}
