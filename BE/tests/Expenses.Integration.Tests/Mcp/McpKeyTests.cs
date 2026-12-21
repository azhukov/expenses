using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Expenses.Application.Services;
using Expenses.Integration.Tests.Harness;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Expenses.Integration.Tests.Mcp;

/// <summary>
/// Scenarios from access-control, "The MCP host requires a user key" and "A key is never written to
/// logs or errors"; from user-accounts, "A user regenerates their own MCP key" (the MCP half); and
/// from api-surface, the add-users scenarios of "Both interfaces expose the same behaviour" (add-users
/// D9). The MCP host runs as the real process, over stdio and over HTTP, beside the real HTTP host
/// that issues the keys.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class McpKeyTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string KeySetting = "EXPENSES_MCP_KEY";

    private static readonly DateTime s_at = new(2026, 12, 1, 18, 0, 0, DateTimeKind.Unspecified);

    private static int s_sequence;

    private readonly string _contentRoot = Directory.CreateTempSubdirectory("expenses-mcp-key-tests-").FullName;

    private SeparateLedger _ledger = null!;

    public async Task InitializeAsync() => _ledger = await SeparateLedger.Open(postgres, "mcp_keys");

    public async Task DisposeAsync()
    {
        await _ledger.DisposeAsync();

        try
        {
            Directory.Delete(_contentRoot, recursive: true);
        }
        catch (IOException)
        {
            // A log file the killed process still held; the temp directory is reclaimed later.
        }
    }

    [Fact]
    public async Task Stdio_without_a_key_does_not_start()
    {
        await using var process = ExpensesMcpProcess.Start(_ledger.ConnectionString, _contentRoot);

        Assert.True(await process.Exited(TimeSpan.FromSeconds(30)), "The host kept running without a key.");
        Assert.Contains(KeySetting, process.StandardErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stdio_with_an_unknown_key_does_not_start()
    {
        string unknown = McpKeys.Generate();

        await using var process = ExpensesMcpProcess.Start(_ledger.ConnectionString, _contentRoot, (KeySetting, unknown));

        Assert.True(await process.Exited(TimeSpan.FromSeconds(30)), "The host kept running with a key nobody holds.");
        Assert.DoesNotContain(unknown, process.StandardErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(unknown[McpKeys.Prefix.Length..], process.StandardErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_regenerated_key_takes_effect_over_stdio_at_once()
    {
        string email = await _ledger.NewUser("stdio");
        using var api = _ledger.Client(email);
        string key = await GenerateKey(api);

        await using var process = ExpensesMcpProcess.Start(_ledger.ConnectionString, _contentRoot, (KeySetting, key));
        await using var client = await McpClient.CreateAsync(new StreamClientTransport(process.StandardInput, process.StandardOutput));
        Assert.NotEqual(true, (await client.CallToolAsync("count_purchases", new Dictionary<string, object?>())).IsError);

        await GenerateKey(api);

        var refused = await client.CallToolAsync("record_purchase", RecordArguments(4.40m));

        Assert.True(refused.IsError is true, Text(refused));
        Assert.Contains("key", Text(refused), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await SeparateLedger.Count(api));
    }

    [Fact]
    public async Task An_HTTP_tool_call_without_a_key_is_refused()
    {
        await using var mcp = await HttpMcp.Start(_ledger.ConnectionString, _contentRoot);

        var response = await mcp.Raw(key: null, ToolCall("list_purchases", new { }));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("occurredAt", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tool_call_acts_as_the_keys_user()
    {
        string email = await _ledger.NewUser("friend");
        string key = await GenerateKey(_ledger.Client(email));
        await using var mcp = await HttpMcp.Start(_ledger.ConnectionString, _contentRoot);
        await using var client = await mcp.Client(key);

        var recorded = await client.CallToolAsync("record_purchase", RecordArguments(5.50m));

        Assert.True(recorded.IsError is not true, Text(recorded));
        long id = JsonDocument.Parse(Text(recorded)).RootElement.GetProperty("purchase").GetProperty("id").GetInt64();
        Assert.Equal(await _ledger.UserId(email), await _ledger.Scalar<int>($"SELECT user_id FROM purchases WHERE id = {id}"));
    }

    [Fact]
    public async Task Regenerating_replaces_the_old_key()
    {
        using var api = _ledger.Client(await _ledger.NewUser("rotating"));
        string old = await GenerateKey(api);
        string current = await GenerateKey(api);
        await using var mcp = await HttpMcp.Start(_ledger.ConnectionString, _contentRoot);

        Assert.Equal(HttpStatusCode.Unauthorized, (await mcp.Raw(old, ToolCall("count_purchases", new { }))).StatusCode);

        await using var client = await mcp.Client(current);
        Assert.NotEqual(true, (await client.CallToolAsync("count_purchases", new Dictionary<string, object?>())).IsError);
    }

    [Fact]
    public async Task A_regenerated_key_takes_effect_over_HTTP_at_once()
    {
        using var api = _ledger.Client(await _ledger.NewUser("moving"));
        string key = await GenerateKey(api);
        await using var mcp = await HttpMcp.Start(_ledger.ConnectionString, _contentRoot);
        await using (var client = await mcp.Client(key))
        {
            Assert.NotEqual(true, (await client.CallToolAsync("count_purchases", new Dictionary<string, object?>())).IsError);
        }

        await GenerateKey(api);

        Assert.Equal(HttpStatusCode.Unauthorized, (await mcp.Raw(key, ToolCall("count_purchases", new { }))).StatusCode);
    }

    [Fact]
    public async Task A_refused_key_is_not_echoed()
    {
        string unknown = McpKeys.Generate();
        await using var mcp = await HttpMcp.Start(_ledger.ConnectionString, _contentRoot);

        var response = await mcp.Raw(unknown, ToolCall("list_purchases", new { }));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain(unknown, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(unknown, mcp.Log, StringComparison.Ordinal);
        Assert.DoesNotContain(unknown[McpKeys.Prefix.Length..], mcp.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Duplicate_guard_spans_interfaces()
    {
        string email = await _ledger.NewUser("both");
        using var api = _ledger.Client(email);
        string key = await GenerateKey(api);
        await using var mcp = await HttpMcp.Start(_ledger.ConnectionString, _contentRoot);
        await using var client = await mcp.Client(key);
        var occurredAt = s_at.AddMinutes(Interlocked.Increment(ref s_sequence));

        var overMcp = await client.CallToolAsync("record_purchase", RecordArguments(6.60m, occurredAt));
        Assert.True(overMcp.IsError is not true, Text(overMcp));
        var overHttp = await api.PostAsJsonAsync("/purchases", SeparateLedger.Purchase(occurredAt, 6.60m), ExpensesApi.Json);

        var body = await ExpensesApi.Read<JsonElement>(overHttp);
        Assert.True(body.GetProperty("alreadyRecorded").GetBoolean());
        Assert.Equal(JsonDocument.Parse(Text(overMcp)).RootElement.GetProperty("purchase").GetProperty("id").GetInt64(), body.GetProperty("id").GetInt64());
    }

    [Fact]
    public async Task Users_and_keys_are_not_managed_over_MCP()
    {
        string key = await GenerateKey(_ledger.Client(await _ledger.NewUser("lister")));
        await using var mcp = await HttpMcp.Start(_ledger.ConnectionString, _contentRoot);
        await using var client = await mcp.Client(key);

        var tools = await client.ListToolsAsync();

        Assert.NotEmpty(tools);
        Assert.DoesNotContain(tools, tool => tool.Name.Contains("user", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(tools, tool => tool.Name.Contains("key", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<string> GenerateKey(HttpClient api)
    {
        var response = await api.PostAsync("/me/mcp-key", content: null);
        response.EnsureSuccessStatusCode();
        return (await ExpensesApi.Read<JsonElement>(response)).GetProperty("key").GetString()!;
    }

    private static Dictionary<string, object?> RecordArguments(decimal amount, DateTime? occurredAt = null) => new()
    {
        ["occurredAt"] = (occurredAt ?? s_at.AddMinutes(Interlocked.Increment(ref s_sequence))).ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
        ["amount"] = amount,
        ["expenses"] = new[] { new Dictionary<string, object?> { ["description"] = "Over MCP", ["amount"] = amount, ["unitCode"] = "PCS" } },
    };

    private static object ToolCall(string tool, object arguments) => new
    {
        jsonrpc = "2.0",
        id = 1,
        method = "tools/call",
        @params = new { name = tool, arguments },
    };

    private static string Text(CallToolResult result)
        => string.Join(Environment.NewLine, result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    /// <summary>The MCP host as a real process on the HTTP transport, on a port of its own.</summary>
    private sealed class HttpMcp : IAsyncDisposable
    {
        private readonly ExpensesMcpProcess _process;
        private readonly HttpClient _http;

        private HttpMcp(ExpensesMcpProcess process, Uri endpoint)
        {
            _process = process;
            Endpoint = endpoint;
            _http = new HttpClient { BaseAddress = endpoint };
        }

        public Uri Endpoint { get; }

        /// <summary>What the process has written so far, from both of its output streams.</summary>
        public string Log => _process.StandardErrorText + _process.StandardOutputText;

        public static async Task<HttpMcp> Start(string connectionString, string contentRoot)
        {
            int port = FreePort();
            var endpoint = new Uri($"http://127.0.0.1:{port}/");
            var process = ExpensesMcpProcess.Start(
                connectionString,
                contentRoot,
                ("EXPENSES_MCP_TRANSPORT", "http"),
                ("ASPNETCORE_URLS", endpoint.ToString()));
            process.CaptureStandardOutput();

            var mcp = new HttpMcp(process, endpoint);
            await mcp.WaitUntilListening();
            return mcp;
        }

        public async Task<McpClient> Client(string key)
            => await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
            {
                Endpoint = Endpoint,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {key}" },
            }));

        /// <summary>A bare JSON-RPC request, for watching a refusal the client library would hide.</summary>
        public async Task<HttpResponseMessage> Raw(string? key, object message)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json"),
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");

            if (key is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            }

            return await _http.SendAsync(request);
        }

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            await _process.DisposeAsync();
        }

        private static int FreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        private async Task WaitUntilListening()
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);

            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    using var socket = new TcpClient();
                    await socket.ConnectAsync(Endpoint.Host, Endpoint.Port);
                    return;
                }
                catch (SocketException)
                {
                    await Task.Delay(200);
                }
            }

            throw new TimeoutException($"The MCP host never listened on {Endpoint}. Its log:{Environment.NewLine}{Log}");
        }
    }
}
