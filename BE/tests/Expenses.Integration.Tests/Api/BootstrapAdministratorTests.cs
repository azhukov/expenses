using System.Net;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from user-accounts, "The first administrator comes from configuration" and "Purchases
/// recorded before users existed belong to the first administrator"; and from access-control, "Sign-in
/// and bootstrap settings fail closed" (the bootstrap half). Each scenario that depends on whether the
/// ledger has been claimed gets a database of its own, because the shared one is claimed by the first
/// host the suite starts (add-users D2).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BootstrapAdministratorTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string BootstrapKey = "Authentication:BootstrapAdmin";

    /// <summary>The last migration before purchases had owners.</summary>
    private const string BeforeUsers = "20261128120000_AddSearchKey";

    private readonly List<ExpensesApi> _hosts = [];
    private readonly HashSet<string> _databases = [];

    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>
    /// Pools are kept per connection string, so each database of its own would otherwise hold idle
    /// connections for the rest of the run, and the container's connection limit is shared.
    /// </summary>
    public async Task DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }

        foreach (string database in _databases)
        {
            NpgsqlConnection.ClearPool(new NpgsqlConnection(database));
        }
    }

    [Fact]
    public async Task A_fresh_ledger_gets_its_administrator()
    {
        string connection = await postgres.ProvisionAnother("bootstrap_fresh");

        Start(connection, (BootstrapKey, "owner@example.com"));

        var users = await Users(connection);
        var only = Assert.Single(users);
        Assert.Equal(("owner@example.com", true), only);
    }

    [Fact]
    public async Task The_setting_is_ignored_once_claimed()
    {
        string connection = await postgres.ProvisionAnother("bootstrap_claimed");

        await Stop(Start(connection, (BootstrapKey, "owner@example.com")));
        Start(connection, (BootstrapKey, "other@example.com"));

        var users = await Users(connection);
        Assert.Equal([("owner@example.com", true)], users);
    }

    [Fact]
    public async Task An_existing_ledger_is_handed_to_its_owner()
    {
        string connection = await postgres.ProvisionAnother("bootstrap_existing");

        await using (var before = Context(connection))
        {
            await before.GetService<IMigrator>().MigrateAsync(BeforeUsers);
        }

        await Execute(connection, """
            INSERT INTO purchases (occurred_at, amount, merchant_raw)
            SELECT timestamp '2026-08-01 09:00:00' + make_interval(days => n), 10.00 + n, 'SHOP ' || n
            FROM generate_series(1, 12) AS n;
            """);

        string before12 = await Fingerprint(connection);

        using var client = Start(connection, signIn: true, (BootstrapKey, GoogleTokens.Owner)).CreateClient();

        var count = await ExpensesApi.Read<CountResponse>(await client.GetAsync("/purchases/count"));
        Assert.Equal(12, count.Count);

        Assert.Equal(before12, await Fingerprint(connection));
        Assert.Equal(
            12L,
            await Scalar<long>(connection, $"""
                SELECT count(*) FROM purchases p JOIN users u ON u.id = p.user_id
                WHERE u.email = '{GoogleTokens.Owner}' AND u.is_admin
                """));
    }

    [Fact]
    public async Task An_unclaimed_ledger_without_a_bootstrap_administrator_stops_the_host()
    {
        string connection = await postgres.ProvisionAnother("bootstrap_missing");

        var error = Record.Exception(() => Start(connection, (BootstrapKey, string.Empty)));

        Assert.NotNull(error);
        Assert.Contains(BootstrapKey, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_claimed_ledger_needs_no_bootstrap_administrator()
    {
        string connection = await postgres.ProvisionAnother("bootstrap_not_needed");

        await Stop(Start(connection, (BootstrapKey, "owner@example.com")));
        using var client = Start(connection, (BootstrapKey, string.Empty)).CreateClient();

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("owner@")]
    [InlineData("own er@example.com")]
    public void A_malformed_bootstrap_administrator_stops_the_host(string value)
    {
        var host = new ExpensesApi(postgres.ConnectionString, (BootstrapKey, value));
        _hosts.Add(host);

        var error = Record.Exception(() => host.CreateClient());

        Assert.NotNull(error);
        Assert.Contains($"'{value}'", error.ToString(), StringComparison.Ordinal);
    }

    private ExpensesApi Start(string connection, params (string Key, string Value)[] settings)
        => Start(connection, signIn: false, settings);

    /// <summary>A host that has run its startup, which is where the claim happens.</summary>
    private ExpensesApi Start(string connection, bool signIn, params (string Key, string Value)[] settings)
    {
        _databases.Add(connection);
        var host = new ExpensesApi(connection, settings) { SignIn = signIn };
        _hosts.Add(host);
        host.CreateClient().Dispose();
        return host;
    }

    private async Task Stop(ExpensesApi host)
    {
        _hosts.Remove(host);
        await host.DisposeAsync();
    }

    private static async Task<List<(string Email, bool IsAdmin)>> Users(string connection)
    {
        await using var context = Context(connection);
        var users = await context.Users.OrderBy(user => user.Id).ToListAsync();
        return [.. users.Select(user => (user.Email, user.IsAdmin))];
    }

    /// <summary>Every purchase column that existed before owners did, so that "unchanged" means it.</summary>
    private static Task<string> Fingerprint(string connection) => Scalar<string>(connection, """
        SELECT md5(string_agg(row(id, occurred_at, amount, merchant_raw, merchant_id, receipt_storage_key,
            receipt_state)::text, '|' ORDER BY id)) FROM purchases
        """);

    private static ExpensesDbContext Context(string connection)
        => new(new DbContextOptionsBuilder<ExpensesDbContext>().UseNpgsql(connection).Options);

    private static async Task Execute(string connection, string sql)
    {
        await using var open = new NpgsqlConnection(connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> Scalar<T>(string connection, string sql)
    {
        await using var open = new NpgsqlConnection(connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private sealed record CountResponse(int Count);
}
