using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;
using Npgsql;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from access-control, "Only allowed email addresses may use the ledger" as the users table
/// decides it, "Sign-in can be switched off only in Development" (whom such a request acts as) and
/// "Every request acts as exactly one user". The host is started with a stale allowlist entry, as a
/// deployment that kept its old variable would be, to show that it grants nothing: only the users
/// table decides (add-users D4, D13).
/// </summary>
/// <remarks>A database of its own, because these scenarios add users and move the first administrator.</remarks>
[Collection(PostgresCollection.Name)]
public sealed class UserGateTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_day = new(2026, 8, 19, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Provisioned once for the class: xUnit makes an instance per test, and a database a previous
    /// test's host still holds pooled connections to cannot be dropped and made again.
    /// </summary>
    private static readonly SemaphoreSlim s_provisioning = new(1, 1);

    private static string? s_connection;

    private string _connection = null!;
    private ExpensesApi _host = null!;

    public async Task InitializeAsync()
    {
        await s_provisioning.WaitAsync();

        try
        {
            if (s_connection is null)
            {
                string connection = await postgres.ProvisionAnother("user_gate");

                // Development migrates and claims; the signed-in hosts then run against the result.
                await using (var claim = new ExpensesApi(connection))
                {
                    claim.CreateClient().Dispose();
                }

                s_connection = connection;
            }
        }
        finally
        {
            s_provisioning.Release();
        }

        _connection = s_connection;

        _host = new ExpensesApi(_connection, ("Authentication:AllowedEmails:1", "listed@example.com"))
        {
            Environment = "Testing",
        };
    }

    /// <summary>The pool is per connection string; idle connections to this database are not kept.</summary>
    public async Task DisposeAsync()
    {
        await _host.DisposeAsync();
        NpgsqlConnection.ClearPool(new NpgsqlConnection(_connection));
    }

    [Fact]
    public async Task An_allowed_address_is_accepted()
    {
        await AddUser("friend@example.com");
        using var client = Client("friend@example.com");

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Letter_case_does_not_matter()
    {
        await AddUser("cased@example.com");
        using var client = Client("Cased@Example.com");

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Another_Google_account_is_forbidden()
    {
        // Named by the allowlist, but no user: the users table is what decides.
        using var client = Client("listed@example.com");

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("occurredAt", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_newly_added_user_is_admitted_without_a_restart()
    {
        using var client = Client("late@example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/purchases")).StatusCode);

        await AddUser("late@example.com");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/purchases")).StatusCode);
    }

    [Fact]
    public async Task Two_users_in_turn()
    {
        await AddUser("turn@example.com");
        using var owner = Client(GoogleTokens.Owner);
        using var turn = Client("turn@example.com");

        long ownersPurchase = await Record(owner, 31.10m);
        long turnsPurchase = await Record(turn, 31.20m);

        var ownerSees = await ListedIds(owner);
        var turnSees = await ListedIds(turn);

        Assert.Contains(ownersPurchase, ownerSees);
        Assert.DoesNotContain(turnsPurchase, ownerSees);
        Assert.Contains(turnsPurchase, turnSees);
        Assert.DoesNotContain(ownersPurchase, turnSees);
    }

    [Fact]
    public async Task Development_without_sign_in_acts_as_the_first_administrator()
    {
        // The first administrator is the lowest identifier among administrators. Making this user the
        // only one means it is not the user the database was claimed by, which user 1 would be anyway.
        int first = await AddUser("first-admin@example.com", isAdmin: true);
        await Execute($"UPDATE users SET is_admin = (id = {first})");

        try
        {
            await using var development = new ExpensesApi(_connection);
            using var client = development.CreateClient();

            long recorded = await Record(client, 31.30m);

            Assert.Equal(first, await Scalar<int>($"SELECT user_id FROM purchases WHERE id = {recorded}"));
        }
        finally
        {
            // The other scenarios sign in as the owner, who must stay an administrator.
            await Execute($"UPDATE users SET is_admin = true WHERE email = '{GoogleTokens.Owner}'");
        }
    }

    private HttpClient Client(string email)
    {
        var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GoogleTokens.Issue(email: email));
        return client;
    }

    private static async Task<long> Record(HttpClient client, decimal amount)
    {
        var response = await client.PostAsJsonAsync(
            "/purchases",
            new
            {
                occurredAt = s_day.AddMinutes(Random.Shared.Next(1, 1_400)),
                amount,
                expenses = new[] { new { description = "Gate", amount, unitCode = "PCS" } },
            },
            ExpensesApi.Json);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ExpensesApi.Json);
        return body.GetProperty("id").GetInt64();
    }

    private static async Task<HashSet<long>> ListedIds(HttpClient client)
    {
        var listed = await client.GetFromJsonAsync<JsonElement>("/purchases?from=2026-08-19&to=2026-08-19&take=200", ExpensesApi.Json);
        return [.. listed.EnumerateArray().Select(purchase => purchase.GetProperty("id").GetInt64())];
    }

    private async Task<int> AddUser(string email, bool isAdmin = false)
        => await Scalar<int>($"INSERT INTO users (email, is_admin) VALUES ('{email}', {isAdmin}) RETURNING id");

    private async Task Execute(string sql)
    {
        await using var open = new NpgsqlConnection(_connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<T> Scalar<T>(string sql)
    {
        await using var open = new NpgsqlConnection(_connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        return (T)(await command.ExecuteScalarAsync())!;
    }
}
