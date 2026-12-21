using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Expenses.Integration.Tests.Harness;

namespace Expenses.Integration.Tests.Api;

/// <summary>
/// Scenarios from purchase-recording (add-users): "A purchase belongs to the user who recorded it",
/// "Another user's purchase does not exist for the caller", and the per-user forms of "Duplicate
/// purchase submissions are absorbed", "The number of recorded purchases can be read", "The ledger can
/// be cleared of all purchases", "A clear must state how many purchases it expects to delete" and "A
/// revision may not duplicate another purchase".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PurchaseOwnershipHttpTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTime s_at = new(2026, 8, 19, 14, 3, 0, DateTimeKind.Unspecified);

    private SeparateLedger _ledger = null!;

    public async Task InitializeAsync() => _ledger = await SeparateLedger.Open(postgres, "purchase_ownership");

    public async Task DisposeAsync() => await _ledger.DisposeAsync();

    [Fact]
    public async Task Recording_assigns_the_caller()
    {
        string friend = await _ledger.NewUser("friend");
        using var client = _ledger.Client(friend);

        long id = await SeparateLedger.Record(client, s_at, 12.40m);

        Assert.Equal(await _ledger.UserId(friend), await _ledger.Scalar<int>($"SELECT user_id FROM purchases WHERE id = {id}"));
    }

    [Fact]
    public async Task Retrieving_another_users_purchase()
    {
        var (owner, friend) = await TwoUsers();
        long id = await SeparateLedger.Record(owner, s_at, 12.40m);

        var response = await friend.GetAsync($"/purchases/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Deleting_another_users_purchase()
    {
        var (owner, friend) = await TwoUsers();
        long id = await SeparateLedger.Record(owner, s_at, 12.40m);

        var response = await friend.DeleteAsync($"/purchases/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/purchases/{id}")).StatusCode);
    }

    [Fact]
    public async Task Revising_another_users_purchase()
    {
        var (owner, friend) = await TwoUsers();
        long id = await SeparateLedger.Record(owner, s_at, 12.40m, "Original");

        var response = await friend.PutAsJsonAsync($"/purchases/{id}", SeparateLedger.Purchase(s_at, 13.10m, "Taken"), ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var unchanged = await owner.GetFromJsonAsync<JsonElement>($"/purchases/{id}", ExpensesApi.Json);
        Assert.Equal(12.40m, unchanged.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Reviewing_another_users_purchase()
    {
        var (owner, friend) = await TwoUsers();
        long id = await SeparateLedger.Record(owner, s_at, 12.40m);

        var response = await friend.PostAsync($"/purchases/{id}/reviewed", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Listing_shows_only_ones_own_purchases()
    {
        var (owner, friend) = await TwoUsers();
        long owners = await SeparateLedger.Record(owner, s_at, 12.40m);
        long friends = await SeparateLedger.Record(friend, s_at.AddHours(1), 7.10m);

        var listed = await friend.GetFromJsonAsync<JsonElement>("/purchases?from=2026-08-01&to=2026-08-31", ExpensesApi.Json);
        var ids = listed.EnumerateArray().Select(purchase => purchase.GetProperty("id").GetInt64()).ToList();

        Assert.Equal([friends], ids);
        Assert.DoesNotContain(owners, ids);
    }

    [Fact]
    public async Task Another_users_identical_purchase_is_not_a_duplicate()
    {
        var (owner, friend) = await TwoUsers();
        long owners = await SeparateLedger.Record(owner, s_at, 12.40m, "Owner's lunch");

        var response = await friend.PostAsJsonAsync("/purchases", SeparateLedger.Purchase(s_at, 12.40m, "Friend's lunch"), ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ExpensesApi.Json);
        Assert.False(body.GetProperty("alreadyRecorded").GetBoolean());
        Assert.NotEqual(owners, body.GetProperty("id").GetInt64());

        var ownersPurchase = await owner.GetFromJsonAsync<JsonElement>($"/purchases/{owners}", ExpensesApi.Json);
        Assert.Equal("Owner's lunch", ownersPurchase.GetProperty("expenses")[0].GetProperty("description").GetString());
    }

    [Fact]
    public async Task Another_users_purchases_are_not_counted()
    {
        var (owner, friend) = await TwoUsers();
        await RecordMany(owner, 12);
        await RecordMany(friend, 3);

        Assert.Equal(3, await SeparateLedger.Count(friend));
        Assert.Equal(12, await SeparateLedger.Count(owner));
    }

    [Fact]
    public async Task Another_users_purchases_survive_a_clear()
    {
        var (owner, friend) = await TwoUsers();
        await RecordMany(owner, 12);
        await RecordMany(friend, 3);

        var response = await friend.DeleteAsync("/purchases?expectedCount=3");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ExpensesApi.Json);
        Assert.Equal(3, body.GetProperty("deleted").GetInt32());
        Assert.Equal(12, await SeparateLedger.Count(owner));
        Assert.Equal(0, await SeparateLedger.Count(friend));
    }

    [Fact]
    public async Task Another_user_recording_does_not_block_a_clear()
    {
        var (owner, friend) = await TwoUsers();
        await RecordMany(friend, 3);
        Assert.Equal(3, await SeparateLedger.Count(friend));

        await SeparateLedger.Record(owner, s_at, 99.00m);
        var response = await friend.DeleteAsync("/purchases?expectedCount=3");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ExpensesApi.Json);
        Assert.Equal(3, body.GetProperty("deleted").GetInt32());
    }

    [Fact]
    public async Task Matching_another_users_purchase_is_not_a_collision()
    {
        var (owner, friend) = await TwoUsers();
        await SeparateLedger.Record(owner, s_at, 12.40m);
        long friends = await SeparateLedger.Record(friend, s_at.AddHours(2), 12.40m);

        var response = await friend.PutAsJsonAsync($"/purchases/{friends}", SeparateLedger.Purchase(s_at, 12.40m), ExpensesApi.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<(HttpClient Owner, HttpClient Friend)> TwoUsers()
        => (_ledger.Client(await _ledger.NewUser("owner")), _ledger.Client(await _ledger.NewUser("friend")));

    private static async Task RecordMany(HttpClient client, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await SeparateLedger.Record(client, s_at.AddDays(i), 1.00m + i);
        }
    }
}
