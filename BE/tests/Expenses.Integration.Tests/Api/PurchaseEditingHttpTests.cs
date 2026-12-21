using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from add-purchase-review-and-edit, api-surface: "Revising, deleting and reviewing are
/// available over both interfaces" ("Revising over HTTP", "A colliding revision names the other
/// purchase", "Deleting over both interfaces", "Marking reviewed over both interfaces"), and the
/// modified "HTTP interface for the browser client" with its status codes and error shape.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PurchaseEditingHttpTests(PostgresFixture postgres)
{
    private static readonly DateTime s_occurred = new(2041, 3, 14, 9, 30, 0, DateTimeKind.Unspecified);

    [Fact]
    public async Task Revising_over_http()
    {
        await using var api = await Api("http_revise");
        using var client = api.CreateClient();
        long id = await GivenPurchase(client, s_occurred, 12.40m);

        var response = await client.PutAsJsonAsync($"/purchases/{id}", new
        {
            occurredAt = s_occurred.AddDays(-1),
            amount = 13.10m,
            expenses = new[]
            {
                new { description = "Bread", amount = 10.00m, unitCode = "PCS" },
                new { description = "Milk", amount = 3.10m, unitCode = "PCS" },
            },
            merchant = new { text = "IDEA" },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ExpensesApi.Read<JsonElement>(response);
        Assert.Equal(id, body.GetProperty("id").GetInt64());
        Assert.Equal(13.10m, body.GetProperty("amount").GetDecimal());
        Assert.Equal("IDEA", body.GetProperty("merchantRaw").GetString());
        Assert.Equal(2, body.GetProperty("expenses").GetArrayLength());
        var read = await ExpensesApi.Read<JsonElement>(await client.GetAsync($"/purchases/{id}"));
        Assert.Equal(13.10m, read.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Revising_a_purchase_that_does_not_exist_over_http()
    {
        await using var api = await Api("http_revise_missing");
        using var client = api.CreateClient();

        var response = await client.PutAsJsonAsync("/purchases/4711", Revision(s_occurred, 1.00m));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("purchase.not_found", (await ExpensesApi.Read<JsonElement>(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_revision_that_does_not_reconcile_over_http()
    {
        await using var api = await Api("http_revise_mismatch");
        using var client = api.CreateClient();
        long id = await GivenPurchase(client, s_occurred, 12.40m);

        var response = await client.PutAsJsonAsync($"/purchases/{id}", new
        {
            occurredAt = s_occurred,
            amount = 13.10m,
            expenses = new[] { new { description = "Bread", amount = 12.40m, unitCode = "PCS" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "purchase.reconciliation_mismatch",
            (await ExpensesApi.Read<JsonElement>(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_colliding_revision_names_the_other_purchase_over_http()
    {
        await using var api = await Api("http_revise_conflict");
        using var client = api.CreateClient();
        long first = await GivenPurchase(client, s_occurred, 12.40m);
        long second = await GivenPurchase(client, s_occurred.AddHours(1), 12.40m);

        var response = await client.PutAsJsonAsync($"/purchases/{second}", Revision(s_occurred, 12.40m));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await ExpensesApi.Read<JsonElement>(response);
        Assert.Equal("purchase.occurrence_conflict", error.GetProperty("code").GetString());
        Assert.Equal(first, error.GetProperty("fields").GetProperty("conflictingPurchaseId").GetInt64());
    }

    [Fact]
    public async Task Deleting_over_http()
    {
        await using var api = await Api("http_delete");
        using var client = api.CreateClient();
        long id = await GivenPurchase(client, s_occurred, 12.40m);

        var deleted = await client.DeleteAsync($"/purchases/{id}");
        var again = await client.DeleteAsync($"/purchases/{id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/purchases/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal("purchase.not_found", (await ExpensesApi.Read<JsonElement>(again)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Marking_reviewed_over_http()
    {
        await using var api = await Api("http_reviewed");
        using var client = api.CreateClient();
        long id = await GivenRead(api, s_occurred, 12.40m, Purchase.ExtractionState.NeedsReview);

        var response = await client.PostAsync($"/purchases/{id}/reviewed", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Reviewed", (await ExpensesApi.Read<JsonElement>(response)).GetProperty("extractionState").GetString());
    }

    [Fact]
    public async Task Marking_a_purchase_not_awaiting_review_over_http()
    {
        await using var api = await Api("http_reviewed_refused");
        using var client = api.CreateClient();
        long id = await GivenRead(api, s_occurred, 12.40m, Purchase.ExtractionState.Extracted);

        var response = await client.PostAsync($"/purchases/{id}/reviewed", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await ExpensesApi.Read<JsonElement>(response);
        Assert.Equal("purchase.review.not_awaiting", error.GetProperty("code").GetString());
        Assert.Equal("Extracted", error.GetProperty("fields").GetProperty("extractionState").GetString());
    }

    [Fact]
    public async Task Listing_purchases_needing_review_over_http()
    {
        await using var api = await Api("http_list_state");
        using var client = api.CreateClient();
        long old = await GivenRead(api, s_occurred.AddYears(-1), 1.00m, Purchase.ExtractionState.NeedsReview);
        long recent = await GivenRead(api, s_occurred, 2.00m, Purchase.ExtractionState.NeedsReview);
        await GivenRead(api, s_occurred.AddDays(1), 3.00m, Purchase.ExtractionState.Extracted);
        await GivenPurchase(client, s_occurred.AddDays(2), 4.00m);

        var response = await client.GetAsync("/purchases?state=NeedsReview");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ids = (await ExpensesApi.Read<JsonElement>(response)).EnumerateArray()
            .Select(purchase => purchase.GetProperty("id").GetInt64());
        Assert.Equal([recent, old], ids);
    }

    [Fact]
    public async Task A_capture_cannot_be_confirmed_as_reviewed_over_http()
    {
        await using var api = await Api("http_capture_reviewed");
        using var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/purchases", new
        {
            occurredAt = s_occurred,
            amount = 1.00m,
            expenses = new[] { new { description = "Line", amount = 1.00m, unitCode = "PCS" } },
            capture = new { fiscalPayload = "https://mapr.tax.gov.me/ic/#/verify?iic=AA&tin=1&crtd=2041-03-14T09:30:00+01:00&prc=1.00", state = "Reviewed" },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "capture.state_invalid",
            (await ExpensesApi.Read<JsonElement>(response)).GetProperty("code").GetString());
    }

    private static object Revision(DateTime occurredAt, decimal amount) => new
    {
        occurredAt,
        amount,
        expenses = new[] { new { description = "Line", amount, unitCode = "PCS" } },
    };

    private static async Task<long> GivenPurchase(HttpClient client, DateTime occurredAt, decimal amount)
    {
        var response = await client.PostAsJsonAsync("/purchases", Revision(occurredAt, amount));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ExpensesApi.Read<JsonElement>(response)).GetProperty("id").GetInt64();
    }

    /// <summary>
    /// A purchase read from a receipt, arranged through the ports: no capture over HTTP reaches a
    /// chosen state on demand, and only the state matters here.
    /// </summary>
    private static async Task<long> GivenRead(ExpensesApi api, DateTime occurredAt, decimal amount, Purchase.ExtractionState state)
    {
        var purchase = Purchase.Record(
            userId: 1,
            occurredAt,
            amount,
            [Expense.Record("Line", amount)],
            receipt: new StoredReceiptFile($"zz/{amount:0.00}", "image/jpeg", 10).AsReceipt(),
            extraction: state);

        using (var scope = api.Resolve<IServiceScopeFactory>().CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPurchaseRepository>().Add(purchase);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges();
        }

        return purchase.Id;
    }

    private async Task<ExpensesApi> Api(string database)
        => new(await postgres.ProvisionAnother(database), ("Extraction:Vision:Engine", "placeholder"));
}
