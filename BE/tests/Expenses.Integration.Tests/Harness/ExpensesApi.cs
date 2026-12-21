using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Expenses.Integration.Tests.Harness;

/// <summary>
/// The real HTTP host over the container database. Nothing is stubbed: the adapter is under test
/// precisely because it must contain no rule of its own (D1), and only running it proves that.
/// </summary>
/// <remarks>
/// The entry point is named by a public type of the API assembly rather than by <c>Program</c>:
/// both hosts have one of those, and the test project references both.
/// </remarks>
public sealed class ExpensesApi(string connectionString, params (string Key, string Value)[] settings)
    : WebApplicationFactory<Expenses.Api.ErrorResponse>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Left unset (the factory's default, the source directory) unless a test needs an isolated
    /// place to look for what the host wrote to disk, e.g. log files under logs/.
    /// </summary>
    public string? ContentRoot { get; init; }

    /// <summary>
    /// Left unset (the factory's default, Development) unless a test needs configuration that
    /// appsettings.Development.json would otherwise add to, e.g. an exact list of allowed origins.
    /// </summary>
    public string? Environment { get; init; }

    /// <summary>
    /// Whether the host requires sign-in, trusting <see cref="GoogleTokens"/> in place of Google, with
    /// <see cref="GoogleTokens.Owner"/> as the first administrator, and whether clients it creates
    /// carry a token for that address. Left unset, it is on for any environment but Development,
    /// because only Development may run without sign-in (add-google-sign-in D3).
    /// </summary>
    public bool? SignIn { get; init; }

    private bool SignsIn => SignIn ?? (Environment is not null && Environment != Environments.Development);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        if (!SignsIn)
        {
            return;
        }

        // Test services are applied after the host's own, so this post-configuration runs after the
        // one JwtBearer registers and replaces the Google discovery it would otherwise fetch.
        builder.ConfigureTestServices(services => services.PostConfigure<JwtBearerOptions>(
            JwtBearerDefaults.AuthenticationScheme,
            options =>
            {
                var configuration = GoogleTokens.Configuration();
                options.Configuration = configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            }));
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);

        if (SignsIn)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GoogleTokens.Issue());
        }
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        if (Environment is not null)
        {
            builder.UseEnvironment(Environment);
        }

        var configuration = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{ExpensesInfrastructure.ConnectionName}"] = connectionString,

            // The suite drives extraction itself, so the drain would otherwise race the tests for
            // the same images.
            ["Extraction:DrainInBackground"] = "false",

            // Whoever starts a host first claims the shared database, so every host names the same
            // first administrator, signed in or not (add-users D2). A test replaces it to watch an
            // unclaimed ledger refuse to start.
            ["Authentication:BootstrapAdmin"] = GoogleTokens.Owner,
        };

        if (SignsIn)
        {
            // Before the test's own settings, so a test can replace any of them.
            configuration["Authentication:Mode"] = "Google";
            configuration["Authentication:Google:ClientId"] = GoogleTokens.ClientId;
        }

        foreach (var (key, value) in settings)
        {
            configuration[key] = value;
        }

        builder.ConfigureHostConfiguration(host => host.AddInMemoryCollection(configuration));

        if (ContentRoot is not null)
        {
            builder.UseContentRoot(ContentRoot);
        }

        return base.CreateHost(builder);
    }

    /// <summary>Resolves a service from the running host, for arranging or asserting directly.</summary>
    public T Resolve<T>()
        where T : notnull => Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    public static async Task<T> Read<T>(HttpResponseMessage response)
        => await response.Content.ReadFromJsonAsync<T>(Json)
        ?? throw new InvalidOperationException($"The response carried no {typeof(T).Name}.");
}
