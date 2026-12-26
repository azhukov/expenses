using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Expenses.Integration.Tests.Persistence;

/// <summary>
/// The migration that adds families applies in both directions, and undoing it loses the families but
/// no user (add-families, Migration Plan).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FamilyMigrationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Families_can_be_added_removed_and_added_again()
    {
        string connection = await postgres.ProvisionAnother("family_migration");
        await using var context = new ExpensesDbContext(
            new DbContextOptionsBuilder<ExpensesDbContext>().UseNpgsql(connection).Options);
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync();
        await context.Database.ExecuteSqlRawAsync(
            "insert into families (name) values ('Home'); update users set family_id = (select id from families);");

        await migrator.MigrateAsync("20261221192136_AddUsers");
        Assert.Equal(1, await Count(context, "select count(*)::int as \"Value\" from users"));
        Assert.Equal(0, await Count(context, "select count(*)::int as \"Value\" from pg_tables where tablename = 'families'"));

        await migrator.MigrateAsync();
        Assert.Equal(1, await Count(context, "select count(*)::int as \"Value\" from users where family_id is null"));
    }

    private static Task<int> Count(ExpensesDbContext context, string sql)
        => context.Database.SqlQueryRaw<int>(sql).SingleAsync();
}
