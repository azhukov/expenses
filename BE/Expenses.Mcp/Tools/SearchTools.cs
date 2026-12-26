using System.ComponentModel;
using Expenses.Application.Dtos;
using Expenses.Application.Services;
using ModelContextProtocol.Server;

namespace Expenses.Mcp.Tools;

/// <summary>
/// Search by meaning over the ledger, for an assistant answering spend questions
/// (add-semantic-expense-search). The results are ranked candidates and the assistant decides which
/// answer the question, so the descriptions say how to read a score as much as what the tool does.
/// </summary>
[McpServerToolType]
public sealed class SearchTools(ExpenseSearchService search)
{
    [McpServerTool(Name = "search_expenses")]
    [Description("""
        Finds recorded expense lines by meaning as well as spelling, across languages: "coffee" finds
        receipt lines printed as "KAFA BARCAFFE 200G". Lines with the same description (ignoring case,
        accents and spacing) come back as one group with the spelling recorded most often, a score,
        the line count and total amount, the category codes in use, and the first and last dates.
        Counts and totals cover only the date range given. Use the totals to answer a spend question
        directly.

        Groups are ranked candidates, not answers. A score compares groups only within one answer and
        means nothing on its own, and no cutoff is applied: judge from each description whether it is
        what the user asked about, and leave out the rest. A null score means the group matched by
        spelling only.

        To see the individual lines behind groups you chose, call this again with `texts` set to their
        descriptions (and the same range) instead of `query`: it then returns lines, each with its
        purchase, date, merchant, amount, quantity, unit, category and who recorded it. Set scope to
        Family when the user asks what the family or household spent.
        """)]
    public async Task<SearchExpensesToolResult> SearchExpenses(
        [Description("What to look for, in any language: a product, a brand, a kind of thing. Omit when passing texts.")] string? query = null,
        [Description("Earliest occurrence date to include, inclusive.")] DateOnly? from = null,
        [Description("Latest occurrence date to include, inclusive.")] DateOnly? to = null,
        [Description("How many groups to return, 1 to 100. Default 20.")] int? limit = null,
        [Description("Descriptions of groups already found, to return their lines instead of groups.")] string[]? texts = null,
        [Description("Whose expenses: Mine, the user's own (the default), or Family, every member of their family.")]
        LedgerScope scope = LedgerScope.Mine,
        CancellationToken cancellationToken = default)
        => texts is null
            ? new SearchExpensesToolResult(await search.SearchGroups(query ?? string.Empty, from, to, limit, scope, cancellationToken), null)
            : new SearchExpensesToolResult(null, await search.Lines(texts, from, to, scope, cancellationToken));

    [McpServerTool(Name = "search_categories")]
    [Description("""
        Finds the categories nearest a query by meaning as well as spelling, using each category's
        name, its parent and short native-language synonyms, so a product word such as "jogurt" finds
        Dairy. Returns code, name, parent code and score, most relevant first; use the code wherever a
        tool takes a category. A score compares results only within one answer: judge from the names
        which category fits. Retired categories are left out unless asked for.
        """)]
    public async Task<IReadOnlyList<CategoryMatchView>> SearchCategories(
        [Description("A product, a kind of spending, or a category name, in any language.")] string query,
        [Description("Include categories that have been retired.")] bool includeInactive = false,
        CancellationToken cancellationToken = default)
        => await search.SearchCategories(query, includeInactive, cancellationToken);
}
