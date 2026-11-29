using System.Net;
using System.Text.Json;
using Expenses.Api;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Testcontainers.PostgreSql;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// The probes a deployment routes on: liveness answers for the process alone, readiness for the
/// database behind it.
/// </summary>
/// <remarks>
/// The unreachable database is put to the check directly rather than to a host, because a host
/// pointed at one never finishes starting — <c>PrepareExpensesDatabase</c> verifies provisioning in
/// every environment (D13), so there would be no endpoint left to probe. What the host tests pin
/// instead is that liveness consults nothing at all, which is the same guarantee from the other
/// side: no dependency can take it down.
/// </remarks>
[Collection(PostgresCollection.Name)]
public sealed class HealthTests(PostgresFixture postgres) : IAsyncLifetime
{
    /// <summary>Port 9 is discard: nothing listens, so the connection is refused rather than hanging.</summary>
    private const string Unreachable =
        "Host=127.0.0.1;Port=9;Database=expenses;Username=expenses;Password=expenses;Timeout=2";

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
    public async Task Liveness_answers_without_consulting_anything()
    {
        using var client = Host().CreateClient();

        var response = await client.GetAsync(HealthEndpoints.LivenessPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await Status(response));
        Assert.Empty(await Checks(response));
    }

    /// <remarks>
    /// Readiness has two checks since add-semantic-expense-search added the embedding one, so the
    /// database check is found by name rather than as the only entry, and the host is given the model
    /// so that the report as a whole can be Healthy.
    /// </remarks>
    [Fact]
    public async Task Readiness_reports_the_database_it_reached()
    {
        using var client = Host(("Embedding:ModelPath", EmbeddingModel.Directory)).CreateClient();

        var response = await client.GetAsync(HealthEndpoints.ReadinessPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await Status(response));

        var database = Named(await Checks(response), DatabaseHealthCheck.Name);
        Assert.Equal("Healthy", database.GetProperty("status").GetString());
    }

    /// <summary>ledger-search, "Readiness reports the degradation".</summary>
    [Fact]
    public async Task Readiness_reports_meaning_search_unavailable_without_failing()
    {
        using var client = Host().CreateClient();

        var response = await client.GetAsync(HealthEndpoints.ReadinessPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Degraded", await Status(response));

        var checks = await Checks(response);
        Assert.Equal("Healthy", Named(checks, DatabaseHealthCheck.Name).GetProperty("status").GetString());
        var embedding = Named(checks, "embedding");
        Assert.Equal("Degraded", embedding.GetProperty("status").GetString());
        Assert.Contains("meaning search is unavailable", embedding.GetProperty("description").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_database_check_is_unhealthy_when_the_database_cannot_be_reached()
    {
        await using var context = new ExpensesDbContext(
            new DbContextOptionsBuilder<ExpensesDbContext>().UseNpgsql(Unreachable).Options);

        var result = await new DatabaseHealthCheck(context).CheckHealthAsync(
            Context,
            CancellationToken.None);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.NotNull(result.Exception);
    }

    /// <remarks>
    /// A database of its own, stopped mid-test, which the shared fixture cannot be. It earns the
    /// extra container: opening a connection is served from Npgsql's pool without reaching the
    /// server, so a check built that way reported a stopped database as healthy and this is the
    /// only arrangement in which that shows.
    /// </remarks>
    [Fact]
    public async Task The_database_check_is_unhealthy_once_the_database_it_reached_stops()
    {
        var container = new PostgreSqlBuilder(PostgresFixture.Image).Build();
        await container.StartAsync();

        try
        {
            await using var context = new ExpensesDbContext(
                new DbContextOptionsBuilder<ExpensesDbContext>()
                    .UseNpgsql(container.GetConnectionString())
                    .Options);

            var check = new DatabaseHealthCheck(context);

            // Warms the pool: the failing case is a probe answered out of it afterwards.
            var before = await check.CheckHealthAsync(Context, CancellationToken.None);
            Assert.Equal(HealthStatus.Healthy, before.Status);

            await container.StopAsync();

            var after = await check.CheckHealthAsync(Context, CancellationToken.None);

            Assert.Equal(HealthStatus.Unhealthy, after.Status);
            Assert.NotNull(after.Exception);
        }
        finally
        {
            await container.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_database_check_is_healthy_against_the_real_database()
    {
        await using var context = new ExpensesDbContext(
            new DbContextOptionsBuilder<ExpensesDbContext>().UseNpgsql(postgres.ConnectionString).Options);

        var result = await new DatabaseHealthCheck(context).CheckHealthAsync(
            Context,
            CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    /// <summary>
    /// The check reads nothing off its registration; it exists because the context requires one,
    /// and the factory throws because nothing here resolves the check through it.
    /// </summary>
    private static HealthCheckContext Context => new()
    {
        Registration = new HealthCheckRegistration(
            DatabaseHealthCheck.Name,
            _ => throw new InvalidOperationException("The check under test is constructed directly."),
            HealthStatus.Unhealthy,
            [HealthTags.Ready]),
    };

    private ExpensesApi Host(params (string Key, string Value)[] settings)
    {
        var host = new ExpensesApi(postgres.ConnectionString, settings);
        _hosts.Add(host);

        return host;
    }

    private static JsonElement Named(JsonElement[] checks, string name)
        => Assert.Single(checks, check => check.GetProperty("name").GetString() == name);

    private static async Task<string?> Status(HttpResponseMessage response)
        => (await Body(response)).GetProperty("status").GetString();

    private static async Task<JsonElement[]> Checks(HttpResponseMessage response)
        => [.. (await Body(response)).GetProperty("checks").EnumerateArray()];

    private static async Task<JsonElement> Body(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
}
