using System.IO.Pipelines;
using Expenses.Application.Interfaces;
using Expenses.Infrastructure;
using Expenses.Mcp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Expenses.Integration.Tests.Harness;

/// <summary>
/// The real MCP server, spoken to by a real MCP client over a pair of in-process pipes. Nothing is
/// stubbed: tool discovery, argument schemas and error reporting are all things only the protocol
/// can demonstrate, and they are exactly what a test of this adapter is for.
/// </summary>
public sealed class ExpensesMcp : IAsyncDisposable
{
    private readonly IHost _host;
    private readonly Pipe _clientToServer = new();
    private readonly Pipe _serverToClient = new();

    private ExpensesMcp(string connectionString, (string Key, string Value)[] settings)
    {
        var builder = Host.CreateApplicationBuilder();

        var configuration = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{ExpensesInfrastructure.ConnectionName}"] = connectionString,

            // The suite drives extraction itself, so a drain would race it for the same images.
            ["Extraction:DrainInBackground"] = "false",

            // Tool calls act as the key's user (add-users D9): the first user, as before users.
            [Expenses.Mcp.McpSignIn.KeySetting] = TestUsers.FirstMcpKey,
        };

        foreach (var (key, value) in settings)
        {
            configuration[key] = value;
        }

        builder.Configuration.AddInMemoryCollection(configuration);

        builder.Services.AddExpensesInfrastructure(builder.Configuration);
        builder.Services
            .AddExpensesMcpServer()
            .WithStreamServerTransport(_clientToServer.Reader.AsStream(), _serverToClient.Writer.AsStream());

        _host = builder.Build();
    }

    public McpClient Client { get; private set; } = null!;

    public IServiceProvider Services => _host.Services;

    public static async Task<ExpensesMcp> Start(
        string connectionString,
        params (string Key, string Value)[] settings)
    {
        await TestUsers.GiveFirstUserTheTestKey(connectionString);

        var server = new ExpensesMcp(connectionString, settings);
        await server._host.StartAsync();

        server.Client = await McpClient.CreateAsync(new StreamClientTransport(
            server._clientToServer.Writer.AsStream(),
            server._serverToClient.Reader.AsStream()));

        return server;
    }

    /// <summary>
    /// Resolves a use case, for arranging state the tools then read. Outside a tool call nothing
    /// establishes whom it acts as, so the scope is given the user a tool call would act as: the
    /// first administrator (add-users D4).
    /// </summary>
    public T Resolve<T>()
        where T : notnull
    {
        var services = _host.Services.CreateScope().ServiceProvider;

        var first = services.GetRequiredService<IUserRepository>().FindFirstAdministrator().GetAwaiter().GetResult()
            ?? throw new InvalidOperationException("The test database has no administrator to act as.");
        services.GetRequiredService<McpCurrentUser>().Establish(first);

        return services.GetRequiredService<T>();
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await _host.StopAsync();
        _host.Dispose();
    }
}
