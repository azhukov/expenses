namespace Expenses.Infrastructure.Search;

/// <summary>
/// The SQL fragments the sweep and the searches share (D2, D6 of add-semantic-expense-search). Text
/// is keyed by the database function <c>search_key</c>, so only how a category becomes a document
/// needs stating here. It is a fragment rather than a view because a view over <c>categories</c>
/// would make PostgreSQL refuse a later migration that alters the columns it reads.
/// </summary>
internal static class SearchSql
{
    /// <summary>
    /// <c>&lt;name&gt; (&lt;parent name&gt;): &lt;synonyms&gt;</c> over <c>categories c</c> left
    /// joined to its parent <c>p</c>. A top-level category drops the parentheses, and one without
    /// synonyms, as every user-created one is, drops the colon (D6).
    /// </summary>
    public const string CategoryDocument =
        "c.name || coalesce(' (' || p.name || ')', '') || coalesce(': ' || nullif(btrim(c.synonyms), ''), '')";

    /// <summary>Every text that is searched by meaning, one row per occurrence, as <c>source_text</c>.</summary>
    public const string SourceTexts = $"""
        select description as source_text from expenses
        union all select name from merchants
        union all select merchant_raw from purchases where merchant_raw is not null
        union all select {CategoryDocument} from categories c left join categories p on p.id = c.parent_id
        """;
}
