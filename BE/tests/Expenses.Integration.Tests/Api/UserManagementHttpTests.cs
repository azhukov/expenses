using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Application.Services;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from user-accounts: "A user is identified by an email address", "Administrators manage
/// users", "A user who owns purchases cannot be deleted", "The last administrator cannot be removed",
/// "A signed-in user can read who they are", "A user regenerates their own MCP key" (the HTTP half)
/// and "An MCP key is long, random and stored only as a hash"; and from api-surface, "Users are
/// managed over HTTP" and "One's own account and MCP key are available over HTTP" (add-users D11).
/// </summary>
/// <remarks>
/// Scenarios about the last administrator need a ledger where exactly one administrator exists, so
/// each gets a database of its own; the rest share one and make users of their own.
/// </remarks>
[Collection(PostgresCollection.Name)]
public sealed class UserManagementHttpTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_at = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Unspecified);

    private readonly List<SeparateLedger> _ledgers = [];

    private SeparateLedger _ledger = null!;

    public async Task InitializeAsync() => _ledger = await Open("user_management");

    public async Task DisposeAsync()
    {
        foreach (var ledger in _ledgers)
        {
            await ledger.DisposeAsync();
        }
    }

    [Fact]
    public async Task Adding_a_user_over_HTTP()
    {
        using var admin = await Administrator();
        string email = $"new-{Guid.NewGuid():N}"[..12] + "@example.com";

        var response = await admin.PostAsJsonAsync("/users", new { email }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await ExpensesApi.Read<JsonElement>(response);
        Assert.True(user.GetProperty("id").GetInt32() > 0);
        Assert.Equal(email, user.GetProperty("email").GetString());
        Assert.False(user.GetProperty("isAdmin").GetBoolean());
    }

    [Fact]
    public async Task An_address_is_reported_in_lower_case()
    {
        using var admin = await Administrator();
        string local = $"New.Person.{Guid.NewGuid():N}"[..19];

        var response = await admin.PostAsJsonAsync("/users", new { email = $"{local}@Example.com" }, ExpensesApi.Json);

        string expected = $"{local}@example.com".ToLowerInvariant();
        Assert.Equal(expected, (await ExpensesApi.Read<JsonElement>(response)).GetProperty("email").GetString());
        Assert.Contains(expected, await EmailsListedBy(admin));
    }

    [Fact]
    public async Task Adding_an_existing_address_over_HTTP()
    {
        using var admin = await Administrator();
        string existing = await _ledger.NewUser("existing");

        var response = await admin.PostAsJsonAsync("/users", new { email = existing }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("user.exists", await Code(response));
    }

    [Fact]
    public async Task Letter_case_does_not_make_a_second_user()
    {
        using var admin = await Administrator();
        string existing = await _ledger.NewUser("cased");

        var response = await admin.PostAsJsonAsync("/users", new { email = existing.ToUpperInvariant() }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1L, await _ledger.Scalar<long>($"SELECT count(*) FROM users WHERE email = '{existing}'"));
    }

    [Fact]
    public async Task A_malformed_address_is_refused()
    {
        using var admin = await Administrator();

        var response = await admin.PostAsJsonAsync("/users", new { email = "friend" }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await ExpensesApi.Read<JsonElement>(response);
        Assert.Equal("user.email_invalid", error.GetProperty("code").GetString());
        Assert.Equal("friend", error.GetProperty("fields").GetProperty("email").GetString());
    }

    [Fact]
    public async Task An_administrator_admits_a_new_user()
    {
        using var admin = await Administrator();
        string email = $"friend-{Guid.NewGuid():N}"[..15] + "@example.com";
        using var friend = _ledger.Client(email);
        Assert.Equal(HttpStatusCode.Forbidden, (await friend.GetAsync("/purchases")).StatusCode);

        await admin.PostAsJsonAsync("/users", new { email }, ExpensesApi.Json);

        var listed = await Listed(admin, email);
        Assert.False(listed.GetProperty("isAdmin").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await friend.GetAsync("/purchases")).StatusCode);
    }

    [Fact]
    public async Task An_administrator_grants_administrator()
    {
        using var admin = await Administrator();
        string email = await _ledger.NewUser("promoted");
        using var promoted = _ledger.Client(email);

        var response = await admin.PutAsJsonAsync($"/users/{await _ledger.UserId(email)}/admin", new { isAdmin = true }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await ExpensesApi.Read<JsonElement>(response)).GetProperty("isAdmin").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await promoted.GetAsync("/users")).StatusCode);
    }

    [Fact]
    public async Task A_user_who_is_not_an_administrator_is_refused()
    {
        string email = await _ledger.NewUser("plain");
        int someone = await _ledger.UserId(await _ledger.NewUser("someone"));
        using var plain = _ledger.Client(email);

        HttpResponseMessage[] refusals =
        [
            await plain.GetAsync("/users"),
            await plain.PostAsJsonAsync("/users", new { email = "x@example.com" }, ExpensesApi.Json),
            await plain.PutAsJsonAsync($"/users/{someone}/admin", new { isAdmin = true }, ExpensesApi.Json),
            await plain.DeleteAsync($"/users/{someone}"),
        ];

        Assert.All(refusals, response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
        Assert.DoesNotContain(GoogleTokens.Owner, await refusals[0].Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(1L, await _ledger.Scalar<long>($"SELECT count(*) FROM users WHERE id = {someone} AND NOT is_admin"));
    }

    [Fact]
    public async Task A_non_administrator_over_HTTP()
    {
        using var plain = _ledger.Client(await _ledger.NewUser("plain"));

        var response = await plain.GetAsync("/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        string? code = await Code(response);
        Assert.Equal("auth.not_administrator", code);
        Assert.NotEqual("auth.forbidden", code);
    }

    [Fact]
    public async Task Deleting_a_user_with_purchases()
    {
        using var admin = await Administrator();
        string email = await _ledger.NewUser("owning");
        using (var owning = _ledger.Client(email))
        {
            for (int i = 0; i < 3; i++)
            {
                await SeparateLedger.Record(owning, s_at.AddDays(i), 2.00m + i);
            }
        }

        var response = await admin.DeleteAsync($"/users/{await _ledger.UserId(email)}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await ExpensesApi.Read<JsonElement>(response);
        Assert.Equal("user.owns_purchases", error.GetProperty("code").GetString());
        Assert.Equal(3, error.GetProperty("fields").GetProperty("purchaseCount").GetInt32());
        Assert.Contains(email, await EmailsListedBy(admin));
    }

    [Fact]
    public async Task Deleting_a_user_without_purchases()
    {
        using var admin = await Administrator();
        string email = await _ledger.NewUser("leaving");
        using var leaving = _ledger.Client(email);
        string key = await GenerateKey(leaving);

        var response = await admin.DeleteAsync($"/users/{await _ledger.UserId(email)}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.DoesNotContain(email, await EmailsListedBy(admin));
        Assert.Equal(HttpStatusCode.Forbidden, (await leaving.GetAsync("/purchases")).StatusCode);

        // The key went with the user: nothing it hashes to is held any more.
        Assert.Equal(0L, await _ledger.Scalar<long>($"SELECT count(*) FROM users WHERE mcp_key_hash = '{McpKeys.Hash(key)}'"));
    }

    [Fact]
    public async Task Deleting_an_unknown_user()
    {
        using var admin = await Administrator();

        var response = await admin.DeleteAsync("/users/987654");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("user.not_found", await Code(response));
    }

    [Fact]
    public async Task The_only_administrator_demotes_themselves()
    {
        var alone = await Open("last_admin_demote");
        using var owner = alone.Client(GoogleTokens.Owner);

        var response = await owner.PutAsJsonAsync($"/users/{await alone.UserId(GoogleTokens.Owner)}/admin", new { isAdmin = false }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("user.last_administrator", await Code(response));
        Assert.True(await alone.Scalar<bool>($"SELECT is_admin FROM users WHERE email = '{GoogleTokens.Owner}'"));
    }

    [Fact]
    public async Task The_only_administrator_cannot_be_deleted()
    {
        var alone = await Open("last_admin_delete");
        using var owner = alone.Client(GoogleTokens.Owner);

        var response = await owner.DeleteAsync($"/users/{await alone.UserId(GoogleTokens.Owner)}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("user.last_administrator", await Code(response));
        Assert.Equal(1L, await alone.Scalar<long>($"SELECT count(*) FROM users WHERE email = '{GoogleTokens.Owner}'"));
    }

    [Fact]
    public async Task One_of_two_administrators_steps_down()
    {
        var pair = await Open("last_admin_pair");
        string friend = await pair.NewUser("friend", isAdmin: true);
        using var owner = pair.Client(GoogleTokens.Owner);

        var response = await owner.PutAsJsonAsync($"/users/{await pair.UserId(GoogleTokens.Owner)}/admin", new { isAdmin = false }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(friend, await pair.Scalar<string>("SELECT email FROM users WHERE is_admin"));
    }

    /// <summary>
    /// The guard is a count, so without a lock two administrators demoting each other at once would
    /// each see the other remaining and both succeed, leaving nobody (D11). One attempt may not
    /// interleave, so the race is run many times.
    /// </summary>
    [Fact]
    public async Task Two_administrators_demoting_each_other_at_once_leave_one()
    {
        var pair = await Open("last_admin_race");
        string friend = await pair.NewUser("friend", isAdmin: true);
        int ownerId = await pair.UserId(GoogleTokens.Owner);
        int friendId = await pair.UserId(friend);
        using var owner = pair.Client(GoogleTokens.Owner);
        using var other = pair.Client(friend);

        for (int round = 0; round < 25; round++)
        {
            await pair.Execute("UPDATE users SET is_admin = true");

            var answers = await Task.WhenAll(
                owner.PutAsJsonAsync($"/users/{friendId}/admin", new { isAdmin = false }, ExpensesApi.Json),
                other.PutAsJsonAsync($"/users/{ownerId}/admin", new { isAdmin = false }, ExpensesApi.Json));

            Assert.Equal(1L, await pair.Scalar<long>("SELECT count(*) FROM users WHERE is_admin"));
            Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Reading_ones_own_account()
    {
        string email = await _ledger.NewUser("self", isAdmin: true);
        using var self = _ledger.Client(email);
        string key = await GenerateKey(self);

        var response = await self.GetAsync("/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        var me = JsonDocument.Parse(body).RootElement;
        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.True(me.GetProperty("isAdmin").GetBoolean());
        Assert.True(me.GetProperty("hasMcpKey").GetBoolean());
        Assert.DoesNotContain(key, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generating_a_key_over_HTTP()
    {
        using var self = _ledger.Client(await _ledger.NewUser("keyed"));
        Assert.False((await self.GetFromJsonAsync<JsonElement>("/me", ExpensesApi.Json)).GetProperty("hasMcpKey").GetBoolean());

        var response = await self.PostAsync("/me/mcp-key", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        string key = (await ExpensesApi.Read<JsonElement>(response)).GetProperty("key").GetString()!;
        Assert.StartsWith(McpKeys.Prefix, key, StringComparison.Ordinal);
        Assert.True((await self.GetFromJsonAsync<JsonElement>("/me", ExpensesApi.Json)).GetProperty("hasMcpKey").GetBoolean());
    }

    [Fact]
    public async Task A_key_is_never_shown_again()
    {
        string email = await _ledger.NewUser("shown", isAdmin: true);
        using var self = _ledger.Client(email);
        string key = await GenerateKey(self);

        string me = await self.GetStringAsync("/me");
        string users = await self.GetStringAsync("/users");

        Assert.DoesNotContain(key, me, StringComparison.Ordinal);
        Assert.DoesNotContain(key, users, StringComparison.Ordinal);
        Assert.DoesNotContain(McpKeys.Hash(key), users, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_database_does_not_hold_the_key()
    {
        string email = await _ledger.NewUser("hashed");
        using var self = _ledger.Client(email);
        string key = await GenerateKey(self);

        Assert.Equal(
            0L,
            await _ledger.Scalar<long>($"SELECT count(*) FROM users WHERE position('{key}' in email || coalesce(mcp_key_hash, '')) > 0"));
        Assert.Equal(McpKeys.Hash(key), await _ledger.Scalar<string>($"SELECT mcp_key_hash FROM users WHERE email = '{email}'"));
    }

    [Fact]
    public async Task Regenerating_replaces_the_stored_key()
    {
        string email = await _ledger.NewUser("rotated");
        using var self = _ledger.Client(email);

        string first = await GenerateKey(self);
        string second = await GenerateKey(self);

        Assert.NotEqual(first, second);
        Assert.Equal(McpKeys.Hash(second), await _ledger.Scalar<string>($"SELECT mcp_key_hash FROM users WHERE email = '{email}'"));
    }

    private async Task<SeparateLedger> Open(string database)
    {
        var ledger = await SeparateLedger.Open(postgres, database);
        _ledgers.Add(ledger);
        return ledger;
    }

    private async Task<HttpClient> Administrator() => _ledger.Client(await _ledger.NewUser("admin", isAdmin: true));

    private static async Task<string> GenerateKey(HttpClient client)
    {
        var response = await client.PostAsync("/me/mcp-key", content: null);
        response.EnsureSuccessStatusCode();
        return (await ExpensesApi.Read<JsonElement>(response)).GetProperty("key").GetString()!;
    }

    private static async Task<List<string>> EmailsListedBy(HttpClient admin)
    {
        var users = await admin.GetFromJsonAsync<JsonElement>("/users", ExpensesApi.Json);
        return [.. users.EnumerateArray().Select(user => user.GetProperty("email").GetString()!)];
    }

    private static async Task<JsonElement> Listed(HttpClient admin, string email)
    {
        var users = await admin.GetFromJsonAsync<JsonElement>("/users", ExpensesApi.Json);
        return users.EnumerateArray().Single(user => user.GetProperty("email").GetString() == email);
    }

    private static async Task<string?> Code(HttpResponseMessage response)
        => (await ExpensesApi.Read<JsonElement>(response)).GetProperty("code").GetString();
}
