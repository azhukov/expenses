using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from reference-data, "Categories carry synonyms used for matching"
/// (add-semantic-expense-search): "Synonyms are not displayed" over both interfaces, and "A synonym
/// is not a code".
/// </summary>
/// <remarks>
/// "A synonym is not a code" passed before synonyms existed, since "mlijeko" was never a code. It is
/// kept as a guard: once synonyms are stored next to codes, resolving a category by either one is
/// the mistake most likely to be made.
/// </remarks>
[Collection(PostgresCollection.Name)]
public sealed class CategorySynonymTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ExpensesApi _api = null!;
    private HttpClient _http = null!;
    private ExpensesMcp _mcp = null!;

    public async Task InitializeAsync()
    {
        await postgres.Migrate();
        _api = new ExpensesApi(postgres.ConnectionString);
        _http = _api.CreateClient();
        _mcp = await ExpensesMcp.Start(postgres.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _api.DisposeAsync();
        await _mcp.DisposeAsync();
    }

    [Fact]
    public async Task Synonyms_are_not_displayed_over_http()
    {
        var listing = await ExpensesApi.Read<JsonElement>(await _http.GetAsync("/categories?includeInactive=true"));

        AssertNoSynonyms(listing);
    }

    [Fact]
    public async Task Synonyms_are_not_displayed_over_mcp()
    {
        var result = await _mcp.Client.CallToolAsync("list_categories", new Dictionary<string, object?> { ["includeInactive"] = true });
        var content = Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(result.Content[0]);

        Assert.DoesNotContain("mlijeko", content.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("synonym", content.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_synonym_is_not_a_code()
    {
        var response = await _http.PostAsJsonAsync("/purchases", new
        {
            occurredAt = new DateTime(2038, 1, 2, 9, 15, 0, DateTimeKind.Unspecified),
            amount = 1.20m,
            expenses = new[] { new { description = "Mlijeko 1L", amount = 1.20m, unitCode = "PCS", categoryCode = "mlijeko" } },
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await ExpensesApi.Read<JsonElement>(response);
        Assert.Equal("category.not_found", error.GetProperty("code").GetString());
    }

    private static void AssertNoSynonyms(JsonElement listing)
    {
        var text = listing.GetRawText();
        Assert.NotEqual(0, listing.GetArrayLength());
        Assert.DoesNotContain("mlijeko", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("synonym", text, StringComparison.OrdinalIgnoreCase);
    }
}
