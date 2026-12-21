using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;
using Expenses.Mcp;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Expenses.Integration.Tests.Mcp;

/// <summary>
/// The MCP half of the two-user isolation sweep (add-users task 8.2): every tool that names, lists,
/// counts or searches purchases, called with a second user's key against the first user's data, finds
/// nothing of it and changes nothing of it. Scenarios from purchase-recording, "Another user's purchase
/// does not exist for the caller"; receipt-ingestion, "A receipt image is retrievable only by its
/// purchase's owner" and "A capture can be confirmed only by the user who captured it"; and
/// ledger-search, "Expense search sees only the caller's expenses".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class McpOwnershipTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string OwnersDescription = "OWNERONLY KAFA 200G";

    private static readonly DateTime s_at = new(2026, 12, 5, 11, 0, 0, DateTimeKind.Unspecified);

    private static int s_seed;

    private SeparateLedger _ledger = null!;
    private HttpClient _owner = null!;
    private ExpensesMcp _friend = null!;
    private long _purchase;
    private string _ownersCapture = null!;
    private string _before = null!;

    public async Task InitializeAsync()
    {
        _ledger = await SeparateLedger.Open(
            postgres,
            "mcp_ownership",
            ("Extraction:Vision:Engine", "placeholder"),
            ("Extraction:Portal:BaseAddress", "http://127.0.0.1:9"),
            ("Extraction:Portal:TimeoutMilliseconds", "250"));

        _owner = _ledger.Client(await _ledger.NewUser("owner"));
        _purchase = await Confirm(await Capture(), OwnersDescription, 9.90m);
        _ownersCapture = (await Capture()).GetProperty("tempKey").GetString()!;
        _before = await _owner.GetStringAsync($"/purchases/{_purchase}");

        using var friend = _ledger.Client(await _ledger.NewUser("friend"));
        var key = await friend.PostAsync("/me/mcp-key", content: null);
        key.EnsureSuccessStatusCode();

        _friend = await ExpensesMcp.Start(
            _ledger.ConnectionString,
            (McpSignIn.KeySetting, (await ExpensesApi.Read<JsonElement>(key)).GetProperty("key").GetString()!),
            ("Extraction:Vision:Engine", "placeholder"),
            ("Extraction:Portal:BaseAddress", "http://127.0.0.1:9"),
            ("Extraction:Portal:TimeoutMilliseconds", "250"));
    }

    public async Task DisposeAsync()
    {
        await _friend.DisposeAsync();
        _owner.Dispose();
        await _ledger.DisposeAsync();
    }

    [Theory]
    [InlineData("get_purchase", "id")]
    [InlineData("delete_purchase", "purchaseId")]
    [InlineData("mark_purchase_reviewed", "purchaseId")]
    [InlineData("get_extraction", "purchaseId")]
    [InlineData("rerun_extraction", "purchaseId")]
    [InlineData("confirm_candidates", "purchaseId")]
    [InlineData("discard_candidates", "purchaseId")]
    public async Task Another_users_purchase_is_not_found_by_any_tool_that_names_it(string tool, string argument)
    {
        var result = await Call(tool, new() { [argument] = _purchase });

        AssertNotFound(result);
        await AssertOwnersPurchaseUnchanged();
    }

    [Fact]
    public async Task Revising_another_users_purchase_over_MCP()
    {
        var result = await Call("update_purchase", new()
        {
            ["purchaseId"] = _purchase,
            ["occurredAt"] = Instant(s_at),
            ["amount"] = 1.00m,
            ["expenses"] = Lines("Taken", 1.00m),
        });

        AssertNotFound(result);
        await AssertOwnersPurchaseUnchanged();
    }

    [Fact]
    public async Task Listing_and_counting_over_MCP_show_none_of_another_users_purchases()
    {
        var listed = await Call("list_purchases", new() { ["from"] = "2026-12-01", ["to"] = "2026-12-31" });
        var counted = await Call("count_purchases", []);

        Assert.True(listed.IsError is not true, Text(listed));
        Assert.DoesNotContain(OwnersDescription, Text(listed), StringComparison.Ordinal);
        Assert.Equal(0, JsonDocument.Parse(Text(counted)).RootElement.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Searching_over_MCP_finds_none_of_another_users_lines()
    {
        var byQuery = await Call("search_expenses", new() { ["query"] = OwnersDescription });
        var byText = await Call("search_expenses", new() { ["texts"] = new[] { OwnersDescription } });

        Assert.True(byQuery.IsError is not true, Text(byQuery));
        Assert.DoesNotContain(OwnersDescription, Text(byQuery), StringComparison.Ordinal);
        Assert.True(byText.IsError is not true, Text(byText));
        Assert.DoesNotContain(OwnersDescription, Text(byText), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Confirming_another_users_capture_over_MCP()
    {
        var result = await Call("confirm_capture", new()
        {
            ["capture"] = new Dictionary<string, object?> { ["tempKey"] = _ownersCapture, ["state"] = "Extracted" },
            ["occurredAt"] = Instant(s_at.AddHours(3)),
            ["amount"] = 2.00m,
            ["expenses"] = Lines("Taken", 2.00m),
        });

        Assert.True(result.IsError is true, Text(result));
        Assert.Contains("capture.not_found", Text(result), StringComparison.Ordinal);
        Assert.Equal(0, JsonDocument.Parse(Text(await Call("count_purchases", []))).RootElement.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Recording_over_MCP_is_not_absorbed_into_another_users_purchase()
    {
        var owners = await _owner.GetFromJsonAsync<JsonElement>($"/purchases/{_purchase}", ExpensesApi.Json);

        var result = await Call("record_purchase", new()
        {
            ["occurredAt"] = owners.GetProperty("occurredAt").GetString(),
            ["amount"] = 9.90m,
            ["expenses"] = Lines("Friend's own", 9.90m),
        });

        Assert.True(result.IsError is not true, Text(result));
        var recorded = JsonDocument.Parse(Text(result)).RootElement;
        Assert.False(recorded.GetProperty("alreadyRecorded").GetBoolean());
        Assert.NotEqual(_purchase, recorded.GetProperty("purchase").GetProperty("id").GetInt64());
    }

    private async Task<CallToolResult> Call(string tool, Dictionary<string, object?> arguments)
        => await _friend.Client.CallToolAsync(tool, arguments);

    private static void AssertNotFound(CallToolResult result)
    {
        Assert.True(result.IsError is true, Text(result));
        Assert.Contains("not_found", Text(result), StringComparison.Ordinal);
        Assert.DoesNotContain(OwnersDescription, Text(result), StringComparison.Ordinal);
    }

    private async Task AssertOwnersPurchaseUnchanged()
        => Assert.Equal(_before, await _owner.GetStringAsync($"/purchases/{_purchase}"));

    private async Task<JsonElement> Capture()
    {
        using var form = new MultipartFormDataContent();
        int seed = Interlocked.Increment(ref s_seed);
        var file = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0, (byte)seed, 0x7E, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x05]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "receipt.jpg");

        var response = await _owner.PostAsync("/receipts/capture", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ExpensesApi.Read<JsonElement>(response);
    }

    private async Task<long> Confirm(JsonElement captured, string description, decimal amount)
    {
        var response = await _owner.PostAsJsonAsync(
            "/purchases",
            new
            {
                occurredAt = s_at,
                amount,
                expenses = new[] { new { description, amount, unitCode = "PCS" } },
                capture = new
                {
                    tempKey = captured.GetProperty("tempKey").GetString(),
                    state = captured.GetProperty("state").GetString(),
                },
            },
            ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ExpensesApi.Read<JsonElement>(response)).GetProperty("id").GetInt64();
    }

    private static object[] Lines(string description, decimal amount)
        => [new Dictionary<string, object?> { ["description"] = description, ["amount"] = amount, ["unitCode"] = "PCS" }];

    private static string Instant(DateTime at) => at.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    private static string Text(CallToolResult result)
        => string.Join(Environment.NewLine, result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
