using System.Net;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from access-control: "Sign-in settings fail closed" and "Sign-in can be switched off
/// only in Development".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SignInSettingsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly List<ExpensesApi> _hosts = [];

    public Task InitializeAsync() => postgres.Migrate();

    public async Task DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }
    }

    [Fact]
    public void A_missing_client_ID_stops_the_host()
    {
        var host = Host("Railway", signIn: false, ("Authentication:AllowedEmails:0", GoogleTokens.Owner));

        var error = Record.Exception(() => host.CreateClient());

        Assert.NotNull(error);
        Assert.Contains("Authentication:Google:ClientId", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_allowlist_stops_the_host()
    {
        var host = Host("Railway", signIn: false, ("Authentication:Google:ClientId", GoogleTokens.ClientId));

        var error = Record.Exception(() => host.CreateClient());

        Assert.NotNull(error);
        Assert.Contains("Authentication:AllowedEmails", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("@example.com")]
    [InlineData("owner@")]
    [InlineData("owner@exa@mple.com")]
    public void A_malformed_allowlist_entry_stops_the_host(string entry)
    {
        var host = Host("Testing", signIn: true, ("Authentication:AllowedEmails:0", entry));

        var error = Record.Exception(() => host.CreateClient());

        Assert.NotNull(error);
        Assert.Contains($"'{entry}'", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Development_without_sign_in_accepts_requests()
    {
        using var client = Host(null, signIn: false).CreateClient();

        var response = await client.GetAsync("/purchases");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void Switching_sign_in_off_elsewhere_stops_the_host()
    {
        var host = Host("Railway", signIn: true, ("Authentication:Mode", "Off"));

        var error = Record.Exception(() => host.CreateClient());

        Assert.NotNull(error);
        Assert.Contains("only in Development", error.ToString(), StringComparison.Ordinal);
    }

    private ExpensesApi Host(string? environment, bool signIn, params (string Key, string Value)[] settings)
    {
        var host = new ExpensesApi(postgres.ConnectionString, settings) { Environment = environment, SignIn = signIn };
        _hosts.Add(host);
        return host;
    }
}
