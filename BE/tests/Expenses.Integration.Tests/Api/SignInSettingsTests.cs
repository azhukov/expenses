using System.Net;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from access-control: "Sign-in and bootstrap settings fail closed" (the client ID; the
/// bootstrap half is <see cref="BootstrapAdministratorTests"/>) and "Sign-in can be switched off only
/// in Development". The allowlist scenarios went with the requirement add-users removed: who may sign
/// in is the users table now, so there is no allowlist left to be empty or malformed.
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
        var host = Host("Railway", signIn: false);

        var error = Record.Exception(() => host.CreateClient());

        Assert.NotNull(error);
        Assert.Contains("Authentication:Google:ClientId", error.ToString(), StringComparison.Ordinal);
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
