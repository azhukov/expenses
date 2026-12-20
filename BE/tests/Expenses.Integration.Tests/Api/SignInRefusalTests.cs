using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Expenses.Api;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from access-control: "A refused request is answered in the interface's error shape"
/// and "Health probes and preflights need no token".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SignInRefusalTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Allowed = "http://client.test:5173";

    private ExpensesApi _host = null!;

    public async Task InitializeAsync()
    {
        await postgres.Migrate();
        _host = new ExpensesApi(postgres.ConnectionString, ("Cors:AllowedOrigins:0", Allowed)) { Environment = "Testing" };
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_missing_or_rejected_token_has_its_own_code()
    {
        string forged = GoogleTokens.Issue(key: GoogleTokens.Untrusted);

        foreach (string? token in new[] { null, forged })
        {
            using var client = Client(token);

            var response = await client.GetAsync("/purchases");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("auth.unauthenticated", (await Error(response)).Code);
            Assert.Contains(response.Headers.WwwAuthenticate, value => value.Scheme == "Bearer");
        }
    }

    [Fact]
    public async Task A_forbidden_address_has_its_own_code()
    {
        using var client = Client(GoogleTokens.Issue(email: "someone@example.com"));

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("auth.forbidden", (await Error(response)).Code);
    }

    [Fact]
    public async Task A_refusal_does_not_carry_the_token_or_the_failed_check()
    {
        string expired = GoogleTokens.Issue(expires: DateTime.UtcNow.AddHours(-2));
        using var client = Client(expired);

        var response = await client.GetAsync("/purchases");
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain(expired, body, StringComparison.Ordinal);
        Assert.DoesNotContain("expire", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("lifetime", body, StringComparison.OrdinalIgnoreCase);

        // The default bearer challenge would put the failed check in error_description here.
        Assert.All(response.Headers.WwwAuthenticate, value => Assert.Null(value.Parameter));
    }

    [Fact]
    public async Task A_refusal_is_readable_cross_origin()
    {
        using var client = Client(token: null);
        var request = new HttpRequestMessage(HttpMethod.Get, "/purchases");
        request.Headers.Add("Origin", Allowed);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(Allowed, Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal("auth.unauthenticated", (await Error(response)).Code);
    }

    [Theory]
    [InlineData(HealthEndpoints.LivenessPath)]
    [InlineData(HealthEndpoints.ReadinessPath)]
    public async Task The_health_probes_answer_without_a_token(string path)
    {
        using var client = Client(token: null);

        var response = await client.GetAsync(path);

        // Readiness may itself report the embedding model missing in this host; what matters is
        // that it reported at all rather than asking for sign-in.
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        var report = await ExpensesApi.Read<JsonElement>(response);
        Assert.True(report.TryGetProperty("status", out _));
    }

    [Fact]
    public async Task A_preflight_is_answered_without_a_token()
    {
        using var client = Client(token: null);
        var request = new HttpRequestMessage(HttpMethod.Options, "/purchases");
        request.Headers.Add("Origin", Allowed);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        var response = await client.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(Allowed, Header(response, "Access-Control-Allow-Origin"));
        Assert.Contains("authorization", Header(response, "Access-Control-Allow-Headers") ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Diagnostics_need_a_token()
    {
        using var client = Client(token: null);

        var response = await client.GetAsync("/diagnostics/failure");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private HttpClient Client(string? token)
    {
        var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<ErrorResponse> Error(HttpResponseMessage response)
        => await ExpensesApi.Read<ErrorResponse>(response);

    private static string? Header(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
}
