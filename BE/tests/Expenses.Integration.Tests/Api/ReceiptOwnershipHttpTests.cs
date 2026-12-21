using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from receipt-ingestion (add-users): "A receipt image is retrievable only by its
/// purchase's owner", "A capture can be confirmed only by the user who captured it", "The
/// already-recorded warning considers only the caller's purchases" and "A receipt file shared between
/// users is kept while any purchase refers to it"; and from purchase-recording, "Confirming a capture
/// assigns the caller".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ReceiptOwnershipHttpTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_at = new(2026, 9, 3, 10, 0, 0, DateTimeKind.Unspecified);

    private static int s_seed;

    private SeparateLedger _ledger = null!;

    public async Task InitializeAsync() => _ledger = await SeparateLedger.Open(
        postgres,
        "receipt_ownership",
        ("Extraction:Vision:Engine", "placeholder"),

        // Nothing here should reach the government portal; an address that refuses at once keeps a
        // supplied invoice code from waiting on it.
        ("Extraction:Portal:BaseAddress", "http://127.0.0.1:9"),
        ("Extraction:Portal:TimeoutMilliseconds", "250"));

    public async Task DisposeAsync() => await _ledger.DisposeAsync();

    [Fact]
    public async Task Another_users_receipt_image()
    {
        var (owner, friend) = await TwoUsers();
        long id = await Confirm(owner, await Capture(owner, Jpeg()), 12.40m);

        var response = await friend.GetAsync($"/purchases/{id}/receipt/content");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/purchases/{id}/receipt/content")).StatusCode);
    }

    [Fact]
    public async Task Re_running_another_users_extraction()
    {
        var (owner, friend) = await TwoUsers();
        long id = await Confirm(owner, await Capture(owner, Jpeg()), 12.40m);
        string before = await PurchaseJson(owner, id);

        var response = await friend.PostAsync($"/purchases/{id}/extraction/rerun", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, await PurchaseJson(owner, id));
    }

    [Fact]
    public async Task Confirming_someone_elses_capture()
    {
        var (owner, friend) = await TwoUsers();
        var captured = await Capture(owner, Jpeg());

        var response = await friend.PostAsJsonAsync("/purchases", Confirmation(captured, 12.40m), ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("capture.not_found", (await ExpensesApi.Read<JsonElement>(response)).GetProperty("code").GetString());
        Assert.Equal(0, await SeparateLedger.Count(friend));

        // Still the owner's to confirm.
        await Confirm(owner, captured, 12.40m);
    }

    [Fact]
    public async Task Confirming_a_capture_assigns_the_caller()
    {
        string friendEmail = await _ledger.NewUser("friend");
        using var friend = _ledger.Client(friendEmail);

        long id = await Confirm(friend, await Capture(friend, Jpeg()), 12.40m);

        Assert.Equal(await _ledger.UserId(friendEmail), await _ledger.Scalar<int>($"SELECT user_id FROM purchases WHERE id = {id}"));
    }

    [Fact]
    public async Task The_same_invoice_recorded_by_another_user()
    {
        var (owner, friend) = await TwoUsers();
        // Shaped as a real invoice identification code, 32 hex digits, or the capture does not take it.
        string ikof = Guid.NewGuid().ToString("N").ToUpperInvariant();
        long id = await SeparateLedger.Record(owner, s_at, 12.40m);

        // The owner's purchase carries the invoice code, as a confirmed fiscal capture would leave it.
        await _ledger.Execute($"""
            UPDATE purchases SET fiscal_ikof_supplied = '{ikof}', fiscal_payload_source = 1,
                fiscal_extracted_source = 4, receipt_state = 2
            WHERE id = {id}
            """);

        var friends = await Capture(friend, Jpeg(), ikof);
        var owners = await Capture(owner, Jpeg(), ikof);

        Assert.Equal(JsonValueKind.Null, friends.GetProperty("alreadyRecorded").ValueKind);

        // The control: the same capture by the owner is warned about, so the arrangement is one the
        // warning sees at all.
        Assert.Equal(id, owners.GetProperty("alreadyRecorded").GetProperty("purchaseId").GetInt64());
    }

    [Fact]
    public async Task Two_users_photograph_the_same_receipt()
    {
        var (owner, friend) = await TwoUsers();
        byte[] receipt = Jpeg();
        long owners = await Confirm(owner, await Capture(owner, receipt), 12.40m);
        await Confirm(friend, await Capture(friend, receipt), 12.40m);

        var cleared = await friend.DeleteAsync("/purchases?expectedCount=1");
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);

        var image = await owner.GetAsync($"/purchases/{owners}/receipt/content");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal(receipt, await image.Content.ReadAsByteArrayAsync());
    }

    private async Task<(HttpClient Owner, HttpClient Friend)> TwoUsers()
        => (_ledger.Client(await _ledger.NewUser("owner")), _ledger.Client(await _ledger.NewUser("friend")));

    private static async Task<JsonElement> Capture(HttpClient client, byte[] content, string? ikof = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "receipt.jpg");

        // The invoice code travels inside a fiscal QR payload, which is all the capture accepts.
        if (ikof is not null)
        {
            form.Add(
                new StringContent($"https://mapr.tax.gov.me/ic/#/verify?iic={ikof}&tin=02365928&crtd=2026-09-03T10:00:00+02:00&prc=12.40"),
                "fiscalQr");
        }

        var response = await client.PostAsync("/receipts/capture", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ExpensesApi.Read<JsonElement>(response);
    }

    private static object Confirmation(JsonElement captured, decimal amount) => new
    {
        occurredAt = s_at.AddMinutes(Interlocked.Increment(ref s_seed)),
        amount,
        expenses = new[] { new { description = "Line", amount, unitCode = "PCS" } },
        capture = new
        {
            tempKey = captured.GetProperty("tempKey").GetString(),
            state = captured.GetProperty("state").GetString(),
        },
    };

    private static async Task<long> Confirm(HttpClient client, JsonElement captured, decimal amount)
    {
        var response = await client.PostAsJsonAsync("/purchases", Confirmation(captured, amount), ExpensesApi.Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ExpensesApi.Read<JsonElement>(response)).GetProperty("id").GetInt64();
    }

    private static async Task<string> PurchaseJson(HttpClient client, long id)
        => await client.GetStringAsync($"/purchases/{id}");

    /// <summary>A distinct image each call, so captures never share a file by accident.</summary>
    private static byte[] Jpeg()
    {
        int seed = Interlocked.Increment(ref s_seed);
        return [0xFF, 0xD8, 0xFF, 0xE0, (byte)seed, (byte)(seed >> 8), 0x4A, 0x46, 0x49, 0x46, 0x00, 0x03];
    }
}
