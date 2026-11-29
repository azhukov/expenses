using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Expenses.Infrastructure.Persistence.Migrations;

/// <summary>
/// <c>search_key(text)</c>, the one definition of a normalised text (D2 of
/// add-semantic-expense-search): unaccented, whitespace runs collapsed to one space, trimmed, lower
/// case. The sweep keys vectors by it and every search groups and joins by it, so it is a database
/// function rather than an expression repeated in each query, where two copies could drift.
///
/// Hand-written and with no target model, because the EF model does not change. <c>unaccent</c> is
/// named with its dictionary and schema so the function can be <c>immutable</c>: the one-argument
/// form depends on <c>search_path</c>, which is why PostgreSQL marks it only <c>stable</c>.
/// </summary>
[DbContext(typeof(ExpensesDbContext))]
[Migration("20261128120000_AddSearchKey")]
public partial class AddSearchKey : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("""
            create function search_key(value text) returns text
                language sql immutable strict parallel safe
                return lower(btrim(regexp_replace(
                    public.unaccent('public.unaccent'::regdictionary, value), '\s+', ' ', 'g')));
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("drop function search_key(text);");
}
