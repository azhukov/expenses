using Expenses.Infrastructure.Receipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Infrastructure.Persistence;

/// <summary>
/// What both hosts do to their storage at startup: the database (D15) and the receipt store (D11).
/// Migrating on startup is a development convenience only: two hosts doing it in any other
/// environment would race, and neither should hold DDL rights at runtime — elsewhere a migration
/// bundle is a deployment step.
/// </summary>
public static class DatabaseStartup
{
    public static async Task PrepareExpensesDatabase(
        this IServiceProvider services,
        bool applyMigrations,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ExpensesDbContext>();

        if (applyMigrations)
        {
            await context.Database.MigrateAsync(cancellationToken);
        }

        // Always, in every environment: a database that was provisioned wrongly is not something
        // the ledger can correct at runtime, and it must not start quietly against one (D13).
        await DatabaseProvisioning.Verify(context, cancellationToken);

        // The receipt store is half of what the ledger is stored in now (D11), so it is checked
        // here, beside the database, rather than discovered at the first upload.
        ReceiptFileStore.Verify(scope.ServiceProvider.GetRequiredService<ReceiptStoreOptions>());

        // The temporary store is where every capture lands before it is confirmed, so it is
        // checked with the same urgency as the permanent one.
        TemporaryReceiptFileStore.Verify(scope.ServiceProvider.GetRequiredService<TemporaryReceiptStoreOptions>());
    }

    /// <summary>
    /// Writes the bootstrap address over the placeholder the <c>AddUsers</c> migration created, while
    /// the ledger is still unclaimed (add-users D2). Once claimed, the address is ignored: changing the
    /// setting later must not rename, add or remove anyone. Run by the HTTP host only, after
    /// migrating; the MCP host never claims, as it never migrates (D15).
    /// </summary>
    /// <param name="bootstrapAdmin">The configured address, already checked to be one; null when unset.</param>
    /// <param name="settingKey">The setting's name, for the failure message.</param>
    /// <exception cref="InvalidOperationException">The ledger is unclaimed and no address is configured.</exception>
    public static async Task ClaimFirstAdministrator(
        this IServiceProvider services,
        string? bootstrapAdmin,
        string settingKey,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ExpensesDbContext>();

        // A host that does not migrate may start against a database a deployment step has not
        // migrated yet. There is no placeholder to claim until the migration that makes it has run,
        // and the next start after it will claim it (D15).
        var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);

        if (!applied.Any(migration => migration.EndsWith("_AddUsers", StringComparison.Ordinal)))
        {
            return;
        }

        bool unclaimed = await context.Users.AnyAsync(
            user => user.Email == BootstrapAdministrator.Placeholder,
            cancellationToken);

        if (!unclaimed)
        {
            return;
        }

        if (bootstrapAdmin is null)
        {
            throw new InvalidOperationException(
                $"The ledger has no administrator yet and none is configured. Set {settingKey} to the address of its first administrator.");
        }

        // One statement, guarded by the placeholder itself, so two hosts starting together claim it
        // once. Lower-cased as every address is stored (D1).
        await context.Users
            .Where(user => user.Email == BootstrapAdministrator.Placeholder)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(user => user.Email, bootstrapAdmin.ToLowerInvariant()),
                cancellationToken);
    }
}
