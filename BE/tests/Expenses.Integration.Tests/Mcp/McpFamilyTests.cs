using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;
using Expenses.Mcp;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Expenses.Integration.Tests.Mcp;

/// <summary>
/// The MCP half of a family's ledger (add-families): "Listing the family over either interface", "Taken
/// out of a family", "The same refusal over either interface", and the code a change to a member's
/// purchase is refused with.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class McpFamilyTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_at = new(2026, 12, 5, 11, 0, 0, DateTimeKind.Unspecified);

    private SeparateLedger _ledger = null!;
    private string _friendEmail = null!;
    private HttpClient _owner = null!;
    private HttpClient _friend = null!;
    private ExpensesMcp _assistant = null!;

    public async Task InitializeAsync()
    {
        _ledger = await SeparateLedger.Open(postgres, "mcp_family");
        string owner = await _ledger.NewUser("owner");
        _friendEmail = await _ledger.NewUser("friend");
        await _ledger.Family(owner, _friendEmail);
        _owner = _ledger.Client(owner);
        _friend = _ledger.Client(_friendEmail);

        var key = await _friend.PostAsync("/me/mcp-key", content: null);
        _assistant = await ExpensesMcp.Start(
            _ledger.ConnectionString,
            (McpSignIn.KeySetting, (await ExpensesApi.Read<JsonElement>(key)).GetProperty("key").GetString()!));
    }

    public async Task DisposeAsync()
    {
        await _assistant.DisposeAsync();
        await _ledger.DisposeAsync();
    }

    [Fact]
    public async Task Listing_the_family_over_either_interface()
    {
        long owners = await SeparateLedger.Record(_owner, s_at, 4.00m);
        long friends = await SeparateLedger.Record(_friend, s_at.AddHours(1), 5.00m);

        string overHttp = await _friend.GetStringAsync("/purchases?from=2026-12-01&to=2026-12-31&scope=family");
        string overMcp = Text(await Listing(scope: "Family"));

        Assert.Equal([friends, owners], Ids(overMcp));
        Assert.Equal(Ids(overHttp), Ids(overMcp));
        Assert.Contains("recordedBy", overMcp, StringComparison.Ordinal);
        Assert.Equal([friends], Ids(Text(await Listing(scope: null))));
    }

    [Fact]
    public async Task Searching_the_familys_expenses_over_mcp()
    {
        long owners = await SeparateLedger.Record(_owner, s_at, 4.00m, "HLJEB");

        var family = await _assistant.Client.CallToolAsync("search_expenses", new Dictionary<string, object?> { ["texts"] = new[] { "HLJEB" }, ["scope"] = "Family" });
        var own = await _assistant.Client.CallToolAsync("search_expenses", new Dictionary<string, object?> { ["texts"] = new[] { "HLJEB" } });

        Assert.Contains($"\"purchaseId\":{owners}", Text(family), StringComparison.Ordinal);
        Assert.DoesNotContain($"\"purchaseId\":{owners}", Text(own), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_same_refusal_over_either_interface()
    {
        var capture = new { state = "Extracted", fiscalSource = "RetrievedFromService", fiscalPayload = "https://mapr.tax.gov.me/ic/#/verify?iic=FAMILY-1&tin=02365928" };
        var body = new { occurredAt = s_at, amount = 4.00m, expenses = new[] { new { description = "Coffee", amount = 4.00m, unitCode = "PCS" } }, capture };
        long owners = (await ExpensesApi.Read<JsonElement>(await _owner.PostAsJsonAsync("/purchases", body, ExpensesApi.Json))).GetProperty("id").GetInt64();

        var overHttp = await _friend.PostAsJsonAsync("/purchases", body, ExpensesApi.Json);
        var overMcp = await _assistant.Client.CallToolAsync("confirm_capture", new Dictionary<string, object?>
        {
            ["capture"] = capture,
            ["amount"] = 4.00m,
            ["occurredAt"] = s_at,
            ["expenses"] = body.expenses,
            ["notDuplicateOf"] = new[] { owners },
        });

        Assert.Equal(HttpStatusCode.Conflict, overHttp.StatusCode);
        var error = await ExpensesApi.Read<JsonElement>(overHttp);
        Assert.Equal("purchase.invoice_already_recorded", error.GetProperty("code").GetString());
        Assert.Equal(owners, error.GetProperty("fields").GetProperty("purchaseId").GetInt64());
        Assert.True(overMcp.IsError is true, Text(overMcp));
        Assert.Contains("purchase.invoice_already_recorded", Text(overMcp), StringComparison.Ordinal);
        Assert.Contains($"purchase {owners}", Text(overMcp), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_possible_duplicate_is_answered_over_either_interface()
    {
        long owners = await SeparateLedger.Record(_owner, s_at, 2.90m);
        var lines = new[] { new { description = "Coffee", amount = 2.90m, unitCode = "PCS" } };

        var refused = await _friend.PostAsJsonAsync("/purchases", new { occurredAt = s_at, amount = 2.90m, expenses = lines }, ExpensesApi.Json);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("purchase.possible_duplicate", (await ExpensesApi.Read<JsonElement>(refused)).GetProperty("code").GetString());

        var arguments = new Dictionary<string, object?> { ["occurredAt"] = s_at, ["amount"] = 2.90m, ["expenses"] = lines };
        var refusedOverMcp = await _assistant.Client.CallToolAsync("record_purchase", arguments);
        Assert.Contains("purchase.possible_duplicate", Text(refusedOverMcp), StringComparison.Ordinal);

        arguments["notDuplicateOf"] = new[] { owners };
        var recorded = await _assistant.Client.CallToolAsync("record_purchase", arguments);
        Assert.False(recorded.IsError is true, Text(recorded));

        // The same answer over HTTP, and for a purchase moved onto the owner's.
        long moved = await SeparateLedger.Record(_owner, s_at.AddHours(3), 2.90m);
        long friends = await SeparateLedger.Record(_friend, s_at.AddHours(5), 2.90m);
        var revision = new { occurredAt = s_at.AddHours(3), amount = 2.90m, expenses = lines };
        Assert.Equal(HttpStatusCode.Conflict, (await _friend.PutAsJsonAsync($"/purchases/{friends}", revision, ExpensesApi.Json)).StatusCode);

        var overMcp = await _assistant.Client.CallToolAsync("update_purchase", new Dictionary<string, object?>
        {
            ["purchaseId"] = friends,
            ["occurredAt"] = revision.occurredAt,
            ["amount"] = 2.90m,
            ["expenses"] = lines,
            ["notDuplicateOf"] = new[] { moved },
        });
        Assert.False(overMcp.IsError is true, Text(overMcp));

        long another = await SeparateLedger.Record(_owner, s_at.AddHours(7), 1.00m);
        var different = await _friend.PostAsJsonAsync(
            "/purchases",
            new { occurredAt = s_at.AddHours(7), amount = 1.00m, expenses = new[] { new { description = "Tea", amount = 1.00m, unitCode = "PCS" } }, notDuplicateOf = new[] { another } },
            ExpensesApi.Json);
        Assert.Equal(HttpStatusCode.Created, different.StatusCode);

        long friendsTea = (await ExpensesApi.Read<JsonElement>(different)).GetProperty("id").GetInt64();
        var back = await _friend.PutAsJsonAsync(
            $"/purchases/{friendsTea}",
            new { occurredAt = s_at, amount = 2.90m, expenses = lines, notDuplicateOf = new[] { owners } },
            ExpensesApi.Json);
        Assert.Equal("purchase.occurrence_conflict", (await ExpensesApi.Read<JsonElement>(back)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Taken_out_of_a_family()
    {
        await SeparateLedger.Record(_owner, s_at, 4.00m);
        Assert.Single(Ids(Text(await Listing(scope: "Family"))));

        await _ledger.Execute($"UPDATE users SET family_id = NULL WHERE email = '{_friendEmail}'");

        Assert.Empty(Ids(Text(await Listing(scope: "Family"))));
        Assert.Empty(Ids(await _friend.GetStringAsync("/purchases?scope=family")));
    }

    [Fact]
    public async Task Deleting_a_family_members_purchase_over_MCP()
    {
        long owners = await SeparateLedger.Record(_owner, s_at, 4.00m);

        var result = await _assistant.Client.CallToolAsync("delete_purchase", new Dictionary<string, object?> { ["purchaseId"] = owners });

        Assert.True(result.IsError is true, Text(result));
        Assert.Contains("purchase.not_owner", Text(result), StringComparison.Ordinal);
    }

    private async Task<CallToolResult> Listing(string? scope)
    {
        Dictionary<string, object?> arguments = new() { ["from"] = "2026-12-01", ["to"] = "2026-12-31" };

        if (scope is not null)
        {
            arguments["scope"] = scope;
        }

        return await _assistant.Client.CallToolAsync("list_purchases", arguments);
    }

    private static List<long> Ids(string json)
        => [.. JsonDocument.Parse(json).RootElement.EnumerateArray().Select(purchase => purchase.GetProperty("id").GetInt64())];

    private static string Text(CallToolResult result)
        => string.Join(Environment.NewLine, result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
