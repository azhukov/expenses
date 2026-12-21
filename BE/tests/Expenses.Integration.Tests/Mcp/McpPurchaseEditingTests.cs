using System.Text.Json;
using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;
using Expenses.Infrastructure;
using Expenses.Infrastructure.Persistence;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Integration.Tests.Mcp;

/// <summary>
/// Scenarios from add-purchase-review-and-edit, api-surface: "Revising, deleting and reviewing are
/// available over both interfaces" ("Revising over MCP", "A colliding revision names the other
/// purchase", "Deleting over both interfaces", "Marking reviewed over both interfaces", "Listing
/// purchases needing review over MCP"); the modified "MCP tool surface" ("The delete tool says it
/// cannot be undone"); and a Reviewed purchase's extraction state being legible.
///
/// Each test runs against a database of its own, because listing by state across every date would
/// otherwise see what other classes arranged.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class McpPurchaseEditingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_occurred = new(2042, 5, 6, 10, 0, 0, DateTimeKind.Unspecified);

    private static int s_sequence;

    private static int s_databases;

    private ExpensesMcp _mcp = null!;

    public async Task InitializeAsync()
    {
        // xUnit builds an instance per test, so each gets its own database rather than dropping one
        // a previous test's host is still connected to.
        string connectionString = await postgres.ProvisionAnother(
            $"mcp_editing_{Interlocked.Increment(ref s_databases)}");

        // The MCP host never migrates, so the schema is brought up through the composition root.
        await using (var services = new ServiceCollection()
            .AddLogging()
            .AddExpensesInfrastructure(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{ExpensesInfrastructure.ConnectionName}"] = connectionString,
                })
                .Build())
            .AddSingleton<ICurrentUser>(new FixedCurrentUser(TestUsers.First))
            .BuildServiceProvider())
        {
            await services.PrepareExpensesDatabase(applyMigrations: true);
        }

        _mcp = await ExpensesMcp.Start(connectionString, ("Extraction:Vision:Engine", "placeholder"));
    }

    Task IAsyncLifetime.DisposeAsync() => _mcp.DisposeAsync().AsTask();

    [Fact]
    public async Task The_editing_tools_are_discoverable_and_the_delete_tool_says_it_is_permanent()
    {
        var tools = await _mcp.Client.ListToolsAsync();
        var names = tools.Select(tool => tool.Name).ToList();

        Assert.Contains("update_purchase", names);
        Assert.Contains("delete_purchase", names);
        Assert.Contains("mark_purchase_reviewed", names);
        var delete = tools.Single(tool => tool.Name == "delete_purchase");
        Assert.Contains("permanent", delete.Description!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("get_purchase", delete.Description!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Revising_over_mcp()
    {
        long id = await Record(Next(), 12.40m);
        var occurred = Next();

        var revised = await Call("update_purchase", new Dictionary<string, object?>
        {
            ["purchaseId"] = id,
            ["occurredAt"] = occurred,
            ["amount"] = 13.10m,
            ["expenses"] = new[]
            {
                new { description = "Bread", amount = 10.00m, unitCode = "PCS" },
                new { description = "Milk", amount = 3.10m, unitCode = "PCS" },
            },
        });

        Assert.Equal(id, revised.GetProperty("id").GetInt64());
        Assert.Equal(13.10m, revised.GetProperty("amount").GetDecimal());
        Assert.Equal(2, revised.GetProperty("expenses").GetArrayLength());
    }

    [Fact]
    public async Task A_colliding_revision_names_the_other_purchase_over_mcp()
    {
        var occurred = Next();
        long first = await Record(occurred, 7.70m);
        long second = await Record(Next(), 7.70m);

        string error = await Failing("update_purchase", new Dictionary<string, object?>
        {
            ["purchaseId"] = second,
            ["occurredAt"] = occurred,
            ["amount"] = 7.70m,
            ["expenses"] = new[] { new { description = "Line", amount = 7.70m, unitCode = "PCS" } },
        });

        Assert.Contains("purchase.occurrence_conflict", error, StringComparison.Ordinal);
        Assert.Contains(first.ToString(System.Globalization.CultureInfo.InvariantCulture), error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_over_mcp()
    {
        long id = await Record(Next(), 3.30m);

        var deleted = await Call("delete_purchase", new Dictionary<string, object?> { ["purchaseId"] = id });
        string again = await Failing("delete_purchase", new Dictionary<string, object?> { ["purchaseId"] = id });

        Assert.Equal(id, deleted.GetProperty("purchaseId").GetInt64());
        Assert.Contains("purchase.not_found", again, StringComparison.Ordinal);
        Assert.Contains(
            "purchase.not_found",
            await Failing("get_purchase", new Dictionary<string, object?> { ["id"] = id }),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Marking_reviewed_over_mcp()
    {
        long id = await GivenRead(Next(), 4.40m, Purchase.ExtractionState.NeedsReview);

        var reviewed = await Call("mark_purchase_reviewed", new Dictionary<string, object?> { ["purchaseId"] = id });

        Assert.Equal("Reviewed", reviewed.GetProperty("extractionState").GetString());
    }

    [Fact]
    public async Task A_reviewed_purchase_s_extraction_state_is_legible()
    {
        long id = await GivenRead(Next(), 4.50m, Purchase.ExtractionState.Reviewed);

        var extraction = await Call("get_extraction", new Dictionary<string, object?> { ["purchaseId"] = id });

        Assert.Equal("Reviewed", extraction.GetProperty("state").GetString());
        string summary = extraction.GetProperty("summary").GetString()!;
        Assert.DoesNotContain("unknown", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("checked", summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Listing_purchases_needing_review_over_mcp()
    {
        long old = await GivenRead(s_occurred.AddYears(-3), 5.10m, Purchase.ExtractionState.NeedsReview);
        long recent = await GivenRead(s_occurred.AddYears(1), 5.20m, Purchase.ExtractionState.NeedsReview);
        await GivenRead(Next(), 5.30m, Purchase.ExtractionState.Extracted);

        var listed = await Call("list_purchases", new Dictionary<string, object?> { ["state"] = "NeedsReview" });

        var ids = listed.EnumerateArray().Select(purchase => purchase.GetProperty("id").GetInt64()).ToList();
        Assert.Contains(old, ids);
        Assert.Contains(recent, ids);
        Assert.True(ids.IndexOf(recent) < ids.IndexOf(old), "Most recent first.");
        Assert.All(listed.EnumerateArray(), purchase =>
            Assert.Equal("NeedsReview", purchase.GetProperty("extractionState").GetString()));
    }

    private async Task<long> Record(DateTime occurredAt, decimal amount)
    {
        var recorded = await Call("record_purchase", new Dictionary<string, object?>
        {
            ["occurredAt"] = occurredAt,
            ["amount"] = amount,
            ["expenses"] = new[] { new { description = "Line", amount, unitCode = "PCS" } },
        });

        return recorded.GetProperty("purchase").GetProperty("id").GetInt64();
    }

    /// <summary>A purchase read from a receipt, in a chosen state, arranged through the ports.</summary>
    private async Task<long> GivenRead(DateTime occurredAt, decimal amount, Purchase.ExtractionState state)
    {
        var purchase = Purchase.Record(
            userId: 1,
            occurredAt,
            amount,
            [Expense.Record("Line", amount)],
            receipt: new StoredReceiptFile($"mc/{amount:0.00}", "image/jpeg", 10).AsReceipt(),
            extraction: state);

        using var scope = _mcp.Resolve<IServiceScopeFactory>().CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPurchaseRepository>().Add(purchase);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges();

        return purchase.Id;
    }

    private async ValueTask<string> Failing(string tool, IReadOnlyDictionary<string, object?> arguments)
    {
        var result = await _mcp.Client.CallToolAsync(tool, arguments);

        Assert.True(result.IsError, "The tool call was expected to fail.");

        return string.Join(
            " ",
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));
    }

    private async ValueTask<JsonElement> Call(string tool, IReadOnlyDictionary<string, object?> arguments)
    {
        var result = await _mcp.Client.CallToolAsync(tool, arguments);

        Assert.True(result.IsError is not true, $"{tool} was expected to succeed.");
        var content = Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(result.Content[0]);

        return JsonDocument.Parse(content.Text).RootElement.Clone();
    }

    private static DateTime Next() => s_occurred.AddMinutes(Interlocked.Increment(ref s_sequence));
}
