using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace Expenses.Integration.Tests.Harness;

/// <summary>
/// A database of its own behind a signed-in HTTP host, for scenarios about more than one user
/// (add-users). Each test adds users of its own, under addresses no other test uses, so counts and
/// listings are exact however many tests have run against the same database before it.
/// </summary>
/// <remarks>
/// The database is provisioned once per name for the whole run: xUnit makes an instance per test, and
/// a database a previous test's host still holds pooled connections to cannot be dropped and remade.
/// </remarks>
public sealed class SeparateLedger : IAsyncDisposable
{
    private static readonly SemaphoreSlim s_provisioning = new(1, 1);
    private static readonly Dictionary<string, string> s_provisioned = [];

    private readonly string _connection;

    private SeparateLedger(string connection, params (string Key, string Value)[] settings)
    {
        _connection = connection;
        Host = new ExpensesApi(connection, settings) { Environment = "Testing" };
    }

    public ExpensesApi Host { get; }

    public string ConnectionString => _connection;

    public static async Task<SeparateLedger> Open(
        PostgresFixture postgres,
        string database,
        params (string Key, string Value)[] settings)
    {
        await s_provisioning.WaitAsync();

        try
        {
            if (!s_provisioned.TryGetValue(database, out string? connection))
            {
                connection = await postgres.ProvisionAnother(database);

                // Development migrates and claims the first administrator for the owner.
                await using (var claim = new ExpensesApi(connection))
                {
                    claim.CreateClient().Dispose();
                }

                s_provisioned[database] = connection;
            }

            return new SeparateLedger(connection, settings);
        }
        finally
        {
            s_provisioning.Release();
        }
    }

    /// <summary>A user of its own for this test: <c>label-xxxxxxxx@example.com</c>.</summary>
    public async Task<string> NewUser(string label, bool isAdmin = false)
    {
        string email = $"{label}-{Guid.NewGuid():N}"[..(label.Length + 9)] + "@example.com";
        await Execute($"INSERT INTO users (email, is_admin) VALUES ('{email}', {isAdmin})");
        return email;
    }

    /// <summary>Puts these users in a family of their own, made for this test.</summary>
    public async Task<int> Family(params string[] emails)
    {
        int family = await Scalar<int>($"INSERT INTO families (name) VALUES ('family {Guid.NewGuid():N}') RETURNING id");
        await Execute($"UPDATE users SET family_id = {family} WHERE email IN ({string.Join(", ", emails.Select(email => $"'{email}'"))})");
        return family;
    }

    public async Task<int> UserId(string email)
        => await Scalar<int>($"SELECT id FROM users WHERE email = '{email}'");

    /// <summary>A client signed in as <paramref name="email"/>.</summary>
    public HttpClient Client(string email)
    {
        var client = Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GoogleTokens.Issue(email: email));
        return client;
    }

    /// <summary>Records a one-line purchase and returns its identifier.</summary>
    public static async Task<long> Record(HttpClient client, DateTime occurredAt, decimal amount, string description = "Line")
    {
        var response = await client.PostAsJsonAsync("/purchases", Purchase(occurredAt, amount, description), ExpensesApi.Json);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ExpensesApi.Json);
        return body.GetProperty("id").GetInt64();
    }

    public static object Purchase(DateTime occurredAt, decimal amount, string description = "Line") => new
    {
        occurredAt,
        amount,
        expenses = new[] { new { description, amount, unitCode = "PCS" } },
    };

    public static async Task<int> Count(HttpClient client)
    {
        var body = await client.GetFromJsonAsync<JsonElement>("/purchases/count", ExpensesApi.Json);
        return body.GetProperty("count").GetInt32();
    }

    public async Task Execute(string sql)
    {
        await using var open = new NpgsqlConnection(_connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<T> Scalar<T>(string sql)
    {
        await using var open = new NpgsqlConnection(_connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>The pool is per connection string; idle connections to this database are not kept.</summary>
    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        NpgsqlConnection.ClearPool(new NpgsqlConnection(_connection));
    }
}
