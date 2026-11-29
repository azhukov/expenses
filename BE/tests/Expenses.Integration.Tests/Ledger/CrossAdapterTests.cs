using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Application.Interfaces;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Ledger;

/// <summary>
/// Scenarios from api-surface: "Both interfaces expose the same behaviour" — the same operation
/// over either interface, the same validation outcome, and a duplicate guard that spans them.
/// Two adapters over one Application layer is the whole design (D1); only running both proves it.
/// Also "Searches are available over both interfaces": "Searching expenses over MCP", "Searching
/// expenses over HTTP", "Retrieving lines over both interfaces", "Searching categories over both
/// interfaces" and "A rejected search is rejected the same way".
/// </summary>
/// <remarks>
/// Both hosts load the real model, so the searches compared are the hybrid ones, and the API's
/// background sweep is off: a pass landing between the two calls would change the ranking under the
/// comparison. The searches embed explicitly instead, through <see cref="ISearchIndex"/>.
/// </remarks>
[Collection(PostgresCollection.Name)]
public sealed class CrossAdapterTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_occurred = new(2037, 6, 7, 13, 20, 0, DateTimeKind.Unspecified);

    private static int s_sequence;

    private ExpensesApi _api = null!;
    private HttpClient _http = null!;
    private ExpensesMcp _mcp = null!;

    public async Task InitializeAsync()
    {
        await postgres.Migrate();
        (string, string)[] embedding = [("Embedding:ModelPath", EmbeddingModel.Directory), ("Embedding:Sweep:Enabled", "false")];
        _api = new ExpensesApi(postgres.ConnectionString, embedding);
        _http = _api.CreateClient();
        _mcp = await ExpensesMcp.Start(postgres.ConnectionString, embedding);
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _api.DisposeAsync();
        await _mcp.DisposeAsync();
    }

    [Fact]
    public async Task The_same_operation_over_either_interface_produces_the_same_purchase()
    {
        var overHttp = await ExpensesApi.Read<JsonElement>(await _http.PostAsJsonAsync("/purchases", new
        {
            occurredAt = Next(),
            amount = 8.48m,
            merchant = new { text = "AROMA", taxId = "09940001" },
            expenses = new[]
            {
                new { description = "Sladoled", amount = 4.49m, unitCode = "PCS" },
                new { description = "Cokolada", amount = 3.99m, unitCode = "PCS" },
            },
        }));

        var overMcp = await CallMcp("record_purchase", new Dictionary<string, object?>
        {
            ["occurredAt"] = Next(),
            ["amount"] = 8.48m,
            ["merchant"] = new { text = "AROMA", taxId = "09940001" },
            ["expenses"] = new[]
            {
                new { description = "Sladoled", amount = 4.49m, unitCode = "PCS" },
                new { description = "Cokolada", amount = 3.99m, unitCode = "PCS" },
            },
        });

        var mcpPurchase = overMcp.GetProperty("purchase");

        Assert.Equal(overHttp.GetProperty("amount").GetDecimal(), mcpPurchase.GetProperty("amount").GetDecimal());
        Assert.Equal(
            overHttp.GetProperty("merchantId").GetInt64(),
            mcpPurchase.GetProperty("merchantId").GetInt64());
        Assert.Equal(
            overHttp.GetProperty("expenses").GetArrayLength(),
            mcpPurchase.GetProperty("expenses").GetArrayLength());

        // The same purchase read back over the other interface is the same purchase.
        var readBack = await CallMcp("get_purchase", new Dictionary<string, object?>
        {
            ["id"] = overHttp.GetProperty("id").GetInt64(),
        });

        Assert.Equal(8.48m, readBack.GetProperty("amount").GetDecimal());
        Assert.Equal("AROMA", readBack.GetProperty("merchantRaw").GetString());
    }

    [Fact]
    public async Task The_same_validation_outcome_over_either_interface()
    {
        var occurred = Next();
        var lines = new[]
        {
            new { description = "Shoes", amount = 60.00m, unitCode = "PCS" },
            new { description = "Socks", amount = 18.50m, unitCode = "PCS" },
        };

        var overHttp = await _http.PostAsJsonAsync("/purchases", new { occurredAt = occurred, amount = 80.00m, expenses = lines });
        var httpError = await ExpensesApi.Read<JsonElement>(overHttp);

        var overMcp = await _mcp.Client.CallToolAsync("record_purchase", new Dictionary<string, object?>
        {
            ["occurredAt"] = occurred,
            ["amount"] = 80.00m,
            ["expenses"] = lines,
        });

        string mcpMessage = string.Join(
            " ",
            overMcp.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));

        Assert.Equal(HttpStatusCode.BadRequest, overHttp.StatusCode);
        Assert.True(overMcp.IsError);

        // Both report the same discrepancy, because both are relaying one rule from one place (D1).
        Assert.Equal("purchase.reconciliation_mismatch", httpError.GetProperty("code").GetString());
        Assert.Contains("purchase.reconciliation_mismatch", mcpMessage, StringComparison.Ordinal);
        Assert.Contains("78.50", httpError.GetProperty("message").GetString()!, StringComparison.Ordinal);
        Assert.Contains("78.50", mcpMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_duplicate_guard_spans_interfaces()
    {
        var occurred = Next();

        var overMcp = await CallMcp("record_purchase", new Dictionary<string, object?>
        {
            ["occurredAt"] = occurred,
            ["amount"] = 4.44m,
            ["expenses"] = new[] { new { description = "Tea", amount = 4.44m, unitCode = "PCS" } },
        });

        var overHttp = await _http.PostAsJsonAsync("/purchases", new
        {
            occurredAt = occurred,
            amount = 4.44m,
            expenses = new[] { new { description = "Tea", amount = 4.44m, unitCode = "PCS" } },
        });

        var httpPurchase = await ExpensesApi.Read<JsonElement>(overHttp);

        // The guard is a property of the ledger, not of a front door (D4).
        Assert.Equal(HttpStatusCode.OK, overHttp.StatusCode);
        Assert.True(httpPurchase.GetProperty("alreadyRecorded").GetBoolean());
        Assert.Equal(
            overMcp.GetProperty("purchase").GetProperty("id").GetInt64(),
            httpPurchase.GetProperty("id").GetInt64());
    }

    [Fact]
    public async Task Reference_data_reads_the_same_over_either_interface()
    {
        var overHttp = await ExpensesApi.Read<JsonElement>(await _http.GetAsync("/units"));
        var overMcp = await CallMcp("list_units", new Dictionary<string, object?>());

        Assert.Equal(
            overHttp.EnumerateArray().Select(unit => unit.GetProperty("code").GetString()),
            overMcp.EnumerateArray().Select(unit => unit.GetProperty("code").GetString()));
    }

    /// <summary>api-surface, "Unit aliases are available over both interfaces".</summary>
    [Fact]
    public async Task A_conflicting_alias_is_rejected_the_same_way_on_both_interfaces()
    {
        var overHttp = await _http.PostAsJsonAsync("/units/PACK/aliases", new { alias = "kom" });
        var httpError = await ExpensesApi.Read<JsonElement>(overHttp);

        var overMcp = await _mcp.Client.CallToolAsync("add_unit_alias", new Dictionary<string, object?>
        {
            ["unitCode"] = "PACK",
            ["alias"] = "kom",
        });

        string mcpMessage = string.Join(
            " ",
            overMcp.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));

        Assert.Equal(HttpStatusCode.Conflict, overHttp.StatusCode);
        Assert.True(overMcp.IsError);

        Assert.Equal("unit_alias.conflict", httpError.GetProperty("code").GetString());
        Assert.Contains("unit_alias.conflict", mcpMessage, StringComparison.Ordinal);

        // Both name the alias and the unit it already maps to.
        foreach (string message in new[] { httpError.GetProperty("message").GetString()!, mcpMessage })
        {
            Assert.Contains("kom", message, StringComparison.Ordinal);
            Assert.Contains("PCS", message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Searching_expenses_returns_the_same_groups_over_either_interface()
    {
        await GivenCoffeeInOctober();

        var overHttp = await ExpensesApi.Read<JsonElement>(
            await _http.GetAsync("/expenses/search?query=coffee&from=2037-10-01&to=2037-10-31"));
        var overMcp = await CallMcp("search_expenses", new Dictionary<string, object?>
        {
            ["query"] = "coffee",
            ["from"] = "2037-10-01",
            ["to"] = "2037-10-31",
        });

        var groups = overMcp.GetProperty("groups");
        var coffee = Assert.Single(groups.EnumerateArray(), group => group.GetProperty("description").GetString() == "KAFA BARCAFFE 200G");
        Assert.Equal(2, coffee.GetProperty("lineCount").GetInt32());
        Assert.Equal(6.40m, coffee.GetProperty("total").GetDecimal());
        Assert.Equal(JsonValueKind.Number, coffee.GetProperty("score").ValueKind);
        Assert.Equal(JsonValueKind.Array, coffee.GetProperty("categoryCodes").ValueKind);
        Assert.Equal("2037-10-05", coffee.GetProperty("firstDate").GetString());
        Assert.Equal("2037-10-12", coffee.GetProperty("lastDate").GetString());

        Assert.Equal(Raw(overHttp), Raw(groups));
    }

    [Fact]
    public async Task Retrieving_lines_returns_the_same_lines_over_either_interface()
    {
        await GivenCoffeeInOctober();

        var overHttp = await ExpensesApi.Read<JsonElement>(
            await _http.GetAsync("/expenses/lines?texts=KAFA%20BARCAFFE%20200G&from=2037-10-01&to=2037-10-31"));
        var overMcp = await CallMcp("search_expenses", new Dictionary<string, object?>
        {
            ["texts"] = new[] { "KAFA BARCAFFE 200G" },
            ["from"] = "2037-10-01",
            ["to"] = "2037-10-31",
        });

        var lines = overMcp.GetProperty("lines");
        Assert.Equal(2, lines.GetArrayLength());
        Assert.All(lines.EnumerateArray(), line => Assert.True(line.GetProperty("purchaseId").GetInt64() > 0));
        Assert.Equal(Raw(overHttp), Raw(lines));
    }

    [Fact]
    public async Task Searching_categories_returns_the_same_categories_over_either_interface()
    {
        await Refresh();

        var overHttp = await ExpensesApi.Read<JsonElement>(await _http.GetAsync("/categories/search?query=jogurt"));
        var overMcp = await CallMcp("search_categories", new Dictionary<string, object?> { ["query"] = "jogurt" });

        Assert.Contains(overMcp.EnumerateArray(), category => category.GetProperty("code").GetString() == "DAIRY");
        Assert.Equal(Raw(overHttp), Raw(overMcp));
    }

    [Fact]
    public async Task A_rejected_search_is_rejected_the_same_way_over_either_interface()
    {
        var overHttp = await _http.GetAsync("/expenses/search?query=%20%20");
        var httpError = await ExpensesApi.Read<JsonElement>(overHttp);

        var overMcp = await _mcp.Client.CallToolAsync("search_expenses", new Dictionary<string, object?> { ["query"] = "  " });
        string mcpMessage = string.Join(
            " ",
            overMcp.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));

        Assert.Equal(HttpStatusCode.BadRequest, overHttp.StatusCode);
        Assert.True(overMcp.IsError);
        Assert.Equal("search.query_required", httpError.GetProperty("code").GetString());
        Assert.Contains("search.query_required", mcpMessage, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each item's values, not its text: the two hosts serialise with different settings, so one omits
    /// a null property the other writes, and one escapes an accented letter the other does not.
    /// </summary>
    private static string[] Raw(JsonElement array) => [.. array.EnumerateArray().Select(Canonical)];

    private static string Canonical(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject()
            .Where(property => property.Value.ValueKind != JsonValueKind.Null)
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => $"{property.Name}:{Canonical(property.Value)}")) + "}",
        JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Canonical)) + "]",
        JsonValueKind.String => JsonSerializer.Serialize(element.GetString()),
        _ => element.GetRawText(),
    };

    /// <summary>
    /// Two October lines on purchases of their own, in a month no other test records in, and a
    /// September one the range must leave out. Fixed instants, so a second test arranging the same
    /// lines meets the duplicate guard (D4) rather than doubling them.
    /// </summary>
    private async Task GivenCoffeeInOctober()
    {
        foreach (var occurredAt in new[] { "2037-09-28T09:00:00", "2037-10-05T09:00:00", "2037-10-12T09:00:00" })
        {
            var response = await _http.PostAsJsonAsync("/purchases", new
            {
                occurredAt,
                amount = 3.20m,
                expenses = new[] { new { description = "KAFA BARCAFFE 200G", amount = 3.20m, unitCode = "PCS", categoryCode = "BEVERAGES" } },
            });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        await Refresh();
    }

    private Task Refresh() => _api.Resolve<ISearchIndex>().Refresh();

    private async Task<JsonElement> CallMcp(string tool, IReadOnlyDictionary<string, object?> arguments)
    {
        var result = await _mcp.Client.CallToolAsync(tool, arguments);
        var content = Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(result.Content[0]);

        return JsonDocument.Parse(content.Text).RootElement.Clone();
    }

    private static DateTime Next() => s_occurred.AddMinutes(Interlocked.Increment(ref s_sequence));
}
