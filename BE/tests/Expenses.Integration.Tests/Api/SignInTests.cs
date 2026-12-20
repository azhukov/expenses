using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from access-control: "Ledger requests require a Google identity", "Only tokens Google
/// issued for this client are accepted" and "Only allowed email addresses may use the ledger".
/// </summary>
/// <remarks>
/// The host trusts the harness's own key in place of Google's (add-google-sign-in D4), so every
/// check except fetching Google's keys runs here.
/// </remarks>
[Collection(PostgresCollection.Name)]
public sealed class SignInTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_occurred = new(2026, 12, 20, 9, 0, 0, DateTimeKind.Unspecified);

    private ExpensesApi _host = null!;

    public async Task InitializeAsync()
    {
        await postgres.Migrate();
        _host = new ExpensesApi(postgres.ConnectionString) { Environment = "Testing" };
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_request_without_a_token_is_refused()
    {
        using var client = Client(token: null);

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("occurredAt", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_write_without_a_token_changes_nothing()
    {
        using var owner = Client(GoogleTokens.Issue());
        using var anonymous = Client(token: null);
        long before = await Count(owner);

        var response = await anonymous.PostAsJsonAsync("/purchases", Purchase(), ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(before, await Count(owner));
    }

    [Fact]
    public async Task A_request_with_an_accepted_token_succeeds()
    {
        using var client = Client(GoogleTokens.Issue());

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Basic", "b3duZXI6c2VjcmV0")]
    [InlineData("Token", "anything")]
    public async Task A_credential_that_is_not_a_bearer_token_is_refused(string scheme, string value)
    {
        using var client = Client(token: null);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(scheme, value);

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(GoogleTokens.Issuer)]
    [InlineData(GoogleTokens.BareIssuer)]
    public async Task Both_of_Googles_issuer_spellings_are_accepted(string issuer)
    {
        using var client = Client(GoogleTokens.Issue(issuer: issuer));

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_token_signed_by_another_key_is_refused()
        => await AssertRefused(GoogleTokens.Issue(key: GoogleTokens.Untrusted), HttpStatusCode.Unauthorized);

    [Fact]
    public async Task A_token_from_another_issuer_is_refused()
        => await AssertRefused(GoogleTokens.Issue(issuer: "https://issuer.elsewhere.test"), HttpStatusCode.Unauthorized);

    [Fact]
    public async Task A_token_for_another_client_is_refused()
        => await AssertRefused(GoogleTokens.Issue(audience: "another-client.apps.googleusercontent.com"), HttpStatusCode.Unauthorized);

    [Fact]
    public async Task An_expired_token_is_refused()
        => await AssertRefused(GoogleTokens.Issue(expires: DateTime.UtcNow.AddMinutes(-6)), HttpStatusCode.Unauthorized);

    [Fact]
    public async Task A_token_within_the_clock_skew_tolerance_is_accepted()
    {
        // The other side of "beyond a tolerance for clock skew of at most five minutes": a token a
        // minute past its expiry is still a clock disagreement, not an expired sign-in.
        using var client = Client(GoogleTokens.Issue(expires: DateTime.UtcNow.AddMinutes(-1)));

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task An_unverified_email_is_refused(bool? verified)
        => await AssertRefused(GoogleTokens.Issue(emailVerified: verified), HttpStatusCode.Unauthorized);

    [Fact]
    public async Task An_allowed_address_is_accepted()
    {
        using var client = Client(GoogleTokens.Issue(email: GoogleTokens.Owner));

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Letter_case_does_not_matter()
    {
        using var client = Client(GoogleTokens.Issue(email: "Owner@Example.com"));

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Another_Google_account_is_forbidden()
    {
        using var client = Client(GoogleTokens.Issue(email: "someone@example.com"));

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("occurredAt", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private async Task AssertRefused(string token, HttpStatusCode status)
    {
        using var client = Client(token);

        var response = await client.GetAsync("/purchases");

        Assert.Equal(status, response.StatusCode);
    }

    private HttpClient Client(string? token)
    {
        var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<long> Count(HttpClient client)
    {
        var body = await client.GetFromJsonAsync<JsonElement>("/purchases/count", ExpensesApi.Json);
        return body.GetProperty("count").GetInt64();
    }

    private static object Purchase() => new
    {
        occurredAt = s_occurred.AddSeconds(Random.Shared.Next(1, 86_000)),
        amount = 4.20m,
        expenses = new[] { new { description = "Unsigned", amount = 4.20m, unitCode = "PCS" } },
    };
}
