using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from api-surface, "Families are managed over HTTP", and from families, "Administrators
/// manage families", where the database is what decides (a name differing only in letter case).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FamilyManagementHttpTests(PostgresFixture postgres) : IAsyncLifetime
{
    private SeparateLedger _ledger = null!;

    public async Task InitializeAsync() => _ledger = await SeparateLedger.Open(postgres, "family_management");

    public async Task DisposeAsync() => await _ledger.DisposeAsync();

    [Fact]
    public async Task Creating_a_family_over_HTTP()
    {
        using var admin = await Administrator();
        string name = Named("Home");

        var response = await admin.PostAsJsonAsync("/families", new { name }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var family = await ExpensesApi.Read<JsonElement>(response);
        Assert.True(family.GetProperty("id").GetInt32() > 0);
        Assert.Equal(name, family.GetProperty("name").GetString());
        Assert.Equal(0, family.GetProperty("memberCount").GetInt32());
    }

    [Fact]
    public async Task Renaming_a_family_over_HTTP()
    {
        using var admin = await Administrator();
        string name = Named("home");
        int id = await Create(admin, name);

        var response = await admin.PutAsJsonAsync($"/families/{id}", new { name = name.ToUpperInvariant() }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(name.ToUpperInvariant(), (await ExpensesApi.Read<JsonElement>(response)).GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_name_already_in_use_over_HTTP()
    {
        using var admin = await Administrator();
        string name = Named("Home");
        await Create(admin, name);

        var response = await admin.PostAsJsonAsync("/families", new { name = name.ToUpperInvariant() }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("family.exists", await Code(response));
    }

    [Fact]
    public async Task Joining_and_leaving_a_family_over_HTTP()
    {
        using var admin = await Administrator();
        string name = Named("Home");
        int family = await Create(admin, name);
        string email = await _ledger.NewUser("friend");
        using var friend = _ledger.Client(email);
        string address = $"/users/{await _ledger.UserId(email)}/family";

        var joined = await admin.PutAsJsonAsync(address, new { familyId = family }, ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.Equal(name, (await ExpensesApi.Read<JsonElement>(joined)).GetProperty("family").GetProperty("name").GetString());
        Assert.Equal(name, (await friend.GetFromJsonAsync<JsonElement>("/me", ExpensesApi.Json)).GetProperty("family").GetProperty("name").GetString());

        var refused = await admin.DeleteAsync($"/families/{family}");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("family.has_members", await Code(refused));

        await admin.PutAsJsonAsync(address, new { familyId = (int?)null }, ExpensesApi.Json);
        Assert.Equal(JsonValueKind.Null, (await friend.GetFromJsonAsync<JsonElement>("/me", ExpensesApi.Json)).GetProperty("family").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/families/{family}")).StatusCode);
    }

    [Fact]
    public async Task A_non_administrator_over_HTTP()
    {
        using var plain = _ledger.Client(await _ledger.NewUser("plain"));

        var response = await plain.GetAsync("/families");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("auth.not_administrator", await Code(response));
    }

    private static string Named(string label) => $"{label} {Guid.NewGuid():N}"[..14];

    private static async Task<int> Create(HttpClient admin, string name)
    {
        var response = await admin.PostAsJsonAsync("/families", new { name }, ExpensesApi.Json);
        response.EnsureSuccessStatusCode();
        return (await ExpensesApi.Read<JsonElement>(response)).GetProperty("id").GetInt32();
    }

    private async Task<HttpClient> Administrator() => _ledger.Client(await _ledger.NewUser("admin", isAdmin: true));

    private static async Task<string?> Code(HttpResponseMessage response)
        => (await ExpensesApi.Read<JsonElement>(response)).GetProperty("code").GetString();
}
