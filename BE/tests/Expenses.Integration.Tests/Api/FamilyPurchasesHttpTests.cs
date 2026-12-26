using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Two members of a family and a user outside it (add-families). Scenarios from families, "A family
/// shares its members' purchases" and "Managing a family does not reveal its purchases"; from
/// purchase-recording, "A purchase says who recorded it", "Only its owner may change a purchase",
/// "Listings can cover the family" and "A purchase is visible only to its owner and their family";
/// from receipt-ingestion, "A receipt image is retrievable only within the owner's family"; and from
/// api-surface, "Reads can be asked for the family" and "Changing a family member's purchase has its
/// own code". From ledger-export, "Exporting the family's purchases", "A family export says who recorded
/// each line" and "A family export is named apart".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FamilyPurchasesHttpTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_at = new(2026, 8, 19, 14, 3, 0, DateTimeKind.Unspecified);

    private static int s_seed;

    private SeparateLedger _ledger = null!;
    private string _ownerEmail = null!;
    private string _friendEmail = null!;
    private string _outsiderEmail = null!;
    private HttpClient _owner = null!;
    private HttpClient _friend = null!;
    private HttpClient _outsider = null!;

    public async Task InitializeAsync()
    {
        _ledger = await SeparateLedger.Open(
            postgres,
            "family_purchases",
            ("Extraction:Vision:Engine", "placeholder"),
            ("Extraction:Portal:BaseAddress", "http://127.0.0.1:9"),
            ("Extraction:Portal:TimeoutMilliseconds", "250"));

        _ownerEmail = await _ledger.NewUser("owner");
        _friendEmail = await _ledger.NewUser("friend");
        _outsiderEmail = await _ledger.NewUser("outsider");
        await _ledger.Family(_ownerEmail, _friendEmail);
        _owner = _ledger.Client(_ownerEmail);
        _friend = _ledger.Client(_friendEmail);
        _outsider = _ledger.Client(_outsiderEmail);
    }

    public async Task DisposeAsync() => await _ledger.DisposeAsync();

    [Fact]
    public async Task Retrieving_a_family_members_purchase_says_who_recorded_it()
    {
        long id = await SeparateLedger.Record(_owner, s_at, 12.40m, "Lunch");

        var read = await _friend.GetFromJsonAsync<JsonElement>($"/purchases/{id}", ExpensesApi.Json);
        var own = await _owner.GetFromJsonAsync<JsonElement>($"/purchases/{id}", ExpensesApi.Json);

        Assert.Equal("Lunch", read.GetProperty("expenses")[0].GetProperty("description").GetString());
        Assert.Equal(_ownerEmail, read.GetProperty("recordedBy").GetString());
        Assert.False(read.GetProperty("isMine").GetBoolean());
        Assert.Equal(_ownerEmail, own.GetProperty("recordedBy").GetString());
        Assert.True(own.GetProperty("isMine").GetBoolean());
    }

    [Fact]
    public async Task Retrieving_another_users_purchase_from_outside_the_family()
    {
        long id = await SeparateLedger.Record(_owner, s_at, 12.40m);
        long outside = await SeparateLedger.Record(_outsider, s_at, 12.40m);

        Assert.Equal(HttpStatusCode.NotFound, (await _outsider.GetAsync($"/purchases/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _friend.GetAsync($"/purchases/{outside}")).StatusCode);
    }

    [Fact]
    public async Task Listing_the_familys_month_leaves_out_someone_outside_it()
    {
        long early = await SeparateLedger.Record(_owner, s_at, 12.40m);
        long middle = await SeparateLedger.Record(_friend, s_at.AddHours(1), 7.10m);
        long late = await SeparateLedger.Record(_owner, s_at.AddHours(2), 3.00m);
        await SeparateLedger.Record(_outsider, s_at.AddHours(1), 9.00m);

        var listed = await Listed(_friend, "&scope=family");

        Assert.Equal([late, middle, early], listed.Select(Id));
        Assert.Equal([_ownerEmail, _friendEmail, _ownerEmail], listed.Select(purchase => purchase.GetProperty("recordedBy").GetString()));
        Assert.Equal([middle], (await Listed(_friend, "&scope=family&skip=1&take=1")).Select(Id));
    }

    [Fact]
    public async Task The_scope_is_omitted()
    {
        await SeparateLedger.Record(_owner, s_at, 12.40m);
        long friends = await SeparateLedger.Record(_friend, s_at.AddHours(1), 7.10m);

        Assert.Equal([friends], (await Listed(_friend, string.Empty)).Select(Id));
        Assert.Equal([friends], (await Listed(_friend, "&scope=mine")).Select(Id));
    }

    [Fact]
    public async Task An_unknown_scope_is_rejected()
        => Assert.Equal(HttpStatusCode.BadRequest, (await _friend.GetAsync("/purchases?scope=everyone")).StatusCode);

    [Fact]
    public async Task Asking_for_the_family_without_having_one()
    {
        await SeparateLedger.Record(_owner, s_at, 12.40m);
        long own = await SeparateLedger.Record(_outsider, s_at, 12.40m);

        Assert.Equal([own], (await Listed(_outsider, "&scope=family")).Select(Id));
    }

    [Fact]
    public async Task Purchases_recorded_before_joining_are_shared_and_leaving_takes_them_along()
    {
        long before = await SeparateLedger.Record(_outsider, s_at, 1.00m);
        long owners = await SeparateLedger.Record(_owner, s_at, 2.00m);
        int family = await _ledger.Scalar<int>($"SELECT family_id FROM users WHERE email = '{_ownerEmail}'");

        await _ledger.Execute($"UPDATE users SET family_id = {family} WHERE email = '{_outsiderEmail}'");
        Assert.Equal(HttpStatusCode.OK, (await _friend.GetAsync($"/purchases/{before}")).StatusCode);

        await _ledger.Execute($"UPDATE users SET family_id = NULL WHERE email = '{_outsiderEmail}'");
        Assert.Equal(HttpStatusCode.NotFound, (await _friend.GetAsync($"/purchases/{before}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _outsider.GetAsync($"/purchases/{owners}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _outsider.GetAsync($"/purchases/{before}")).StatusCode);
    }

    [Fact]
    public async Task An_administrator_outside_the_family()
    {
        long id = await SeparateLedger.Record(_owner, s_at, 12.40m);
        using var admin = _ledger.Client(await _ledger.NewUser("admin", isAdmin: true));

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/purchases/{id}")).StatusCode);
    }

    [Fact]
    public async Task A_family_members_receipt_image()
    {
        long id = await RecordWithImage(_owner);

        var seen = await _friend.GetAsync($"/purchases/{id}/receipt/content");
        var hidden = await _outsider.GetAsync($"/purchases/{id}/receipt/content");

        Assert.Equal(HttpStatusCode.OK, seen.StatusCode);
        Assert.Equal("image/jpeg", seen.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task A_family_members_purchase_cannot_be_changed()
    {
        long id = await RecordWithImage(_owner);
        string before = await _owner.GetStringAsync($"/purchases/{id}");

        Func<HttpClient, Task<HttpResponseMessage>>[] changes =
        [
            client => client.PutAsJsonAsync($"/purchases/{id}", SeparateLedger.Purchase(s_at, 1.00m, "Taken"), ExpensesApi.Json),
            client => client.DeleteAsync($"/purchases/{id}"),
            client => client.PostAsync($"/purchases/{id}/reviewed", content: null),
            client => client.DeleteAsync($"/purchases/{id}/receipt"),
            client => client.GetAsync($"/purchases/{id}/extraction"),
            client => client.PostAsync($"/purchases/{id}/extraction/rerun", content: null),
            client => client.PostAsync($"/purchases/{id}/extraction/discard", content: null),
        ];

        foreach (var change in changes)
        {
            var refused = await change(_friend);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("purchase.not_owner", (await ExpensesApi.Read<JsonElement>(refused)).GetProperty("code").GetString());

            Assert.Equal(HttpStatusCode.NotFound, (await change(_outsider)).StatusCode);
        }

        Assert.Equal(before, await _owner.GetStringAsync($"/purchases/{id}"));
    }

    [Fact]
    public async Task Clearing_leaves_the_familys_purchases()
    {
        long owners = await SeparateLedger.Record(_owner, s_at, 12.40m);
        await SeparateLedger.Record(_friend, s_at.AddHours(1), 7.10m);

        Assert.Equal(1, await SeparateLedger.Count(_friend));
        Assert.Equal(HttpStatusCode.OK, (await _friend.DeleteAsync("/purchases?expectedCount=1")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _owner.GetAsync($"/purchases/{owners}")).StatusCode);
    }

    /// <summary>
    /// purchase-recording, "Two ledgers join with a receipt in common" and "One of the two is deleted"
    /// (add-families D9).
    /// </summary>
    [Fact]
    public async Task Two_ledgers_join_with_a_receipt_in_common()
    {
        string payload = $"https://mapr.tax.gov.me/ic/#/verify?iic={Guid.NewGuid():N}&tin=02365928";
        long friends = await RecordInvoice(_friend, s_at, payload);
        long outsiders = await RecordInvoice(_outsider, s_at, payload);
        long unrelated = await SeparateLedger.Record(_friend, s_at.AddHours(1), 3.00m);
        Assert.Null(await AlsoRecordedBy(_friend, friends));

        int family = await _ledger.Scalar<int>($"SELECT family_id FROM users WHERE email = '{_ownerEmail}'");
        await _ledger.Execute($"UPDATE users SET family_id = {family} WHERE email = '{_outsiderEmail}'");

        Assert.Equal(_outsiderEmail, await AlsoRecordedBy(_friend, friends));
        Assert.Equal(_friendEmail, await AlsoRecordedBy(_friend, outsiders));
        Assert.Null(await AlsoRecordedBy(_friend, unrelated));
        Assert.Equal(
            [null, _friendEmail, _outsiderEmail],
            (await Listed(_owner, "&scope=family")).Select(purchase => purchase.GetProperty("alsoRecordedBy").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await _outsider.DeleteAsync($"/purchases/{outsiders}")).StatusCode);
        Assert.Null(await AlsoRecordedBy(_friend, friends));
    }

    [Fact]
    public async Task Exporting_the_familys_purchases()
    {
        long owners = await SeparateLedger.Record(_owner, s_at, 12.40m, "Lunch");
        long friends = await SeparateLedger.Record(_friend, s_at.AddHours(1), 7.10m, "Taxi");
        await SeparateLedger.Record(_outsider, s_at, 9.00m, "Not theirs");

        var response = await _friend.GetAsync("/purchases/export?from=2026-08-01&to=2026-08-31&scope=family");

        Assert.Equal("family-expenses-2026-08-01-to-2026-08-31.csv", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        string[] rows = (await response.Content.ReadAsStringAsync()).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            [
                "purchase_id,occurred_at,merchant,description,quantity,unit,unit_price,list_unit_price,discount_amount,category,amount,recorded_by",
                $"{owners},2026-08-19 14:03:00,,Lunch,1,pcs,,,,,12.40,{_ownerEmail}",
                $"{friends},2026-08-19 15:03:00,,Taxi,1,pcs,,,,,7.10,{_friendEmail}",
            ],
            rows);

        var everything = await _friend.GetAsync("/purchases/export?scope=family");
        Assert.Equal("family-expenses-all.csv", everything.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
    }

    [Fact]
    public async Task Searching_the_familys_expenses_over_http()
    {
        long owners = await SeparateLedger.Record(_owner, s_at, 12.40m, "HLJEB");
        long friends = await SeparateLedger.Record(_friend, s_at.AddHours(1), 7.10m, "HLJEB");

        var groups = await _friend.GetFromJsonAsync<JsonElement>("/expenses/search?query=hljeb&scope=family", ExpensesApi.Json);
        var lines = await _friend.GetFromJsonAsync<JsonElement>("/expenses/lines?texts=HLJEB&scope=family", ExpensesApi.Json);
        var own = await _friend.GetFromJsonAsync<JsonElement>("/expenses/lines?texts=HLJEB", ExpensesApi.Json);

        Assert.Equal(2, groups[0].GetProperty("lineCount").GetInt32());
        Assert.Equal([owners, friends], lines.EnumerateArray().Select(line => line.GetProperty("purchaseId").GetInt64()));
        Assert.Equal(_ownerEmail, lines[0].GetProperty("recordedBy").GetString());
        Assert.Equal([friends], own.EnumerateArray().Select(line => line.GetProperty("purchaseId").GetInt64()));
    }

    private static long Id(JsonElement purchase) => purchase.GetProperty("id").GetInt64();

    private static async Task<List<JsonElement>> Listed(HttpClient client, string query)
        => [.. (await client.GetFromJsonAsync<JsonElement>($"/purchases?from=2026-08-01&to=2026-08-31{query}", ExpensesApi.Json)).EnumerateArray()];

    private static async Task<string?> AlsoRecordedBy(HttpClient client, long id)
        => (await client.GetFromJsonAsync<JsonElement>($"/purchases/{id}", ExpensesApi.Json)).GetProperty("alsoRecordedBy").GetString();

    private static async Task<long> RecordInvoice(HttpClient client, DateTime at, string payload)
    {
        var response = await client.PostAsJsonAsync(
            "/purchases",
            new
            {
                occurredAt = at,
                amount = 9.90m,
                expenses = new[] { new { description = "Line", amount = 9.90m, unitCode = "PCS" } },
                capture = new { state = "Extracted", fiscalSource = "RetrievedFromService", fiscalPayload = payload },
            },
            ExpensesApi.Json);
        response.EnsureSuccessStatusCode();
        return Id(await ExpensesApi.Read<JsonElement>(response));
    }

    private static async Task<long> RecordWithImage(HttpClient client)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0, (byte)Interlocked.Increment(ref s_seed), 0x51, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x07]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "receipt.jpg");
        var captured = await ExpensesApi.Read<JsonElement>(await client.PostAsync("/receipts/capture", form));

        var response = await client.PostAsJsonAsync(
            "/purchases",
            new
            {
                occurredAt = s_at,
                amount = 9.90m,
                expenses = new[] { new { description = "Line", amount = 9.90m, unitCode = "PCS" } },
                capture = new { tempKey = captured.GetProperty("tempKey").GetString(), state = "NeedsReview" },
            },
            ExpensesApi.Json);
        response.EnsureSuccessStatusCode();
        return Id(await ExpensesApi.Read<JsonElement>(response));
    }
}
