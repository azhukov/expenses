using Expenses.Application.Interfaces;
using Expenses.Integration.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Expenses.Integration.Tests.Receipts;

/// <summary>
/// Scenarios from receipt-ingestion: "An image can be captured with no purchase behind it", "A
/// captured image is held temporarily until confirmed", "Orphaned captures are removed
/// automatically" — over the real filesystem-backed temporary store, against a root of this test's
/// own, distinct from the permanent receipt store's root. And from add-users, "A capture can be
/// confirmed only by the user who captured it", at the store: a capture is its owner's alone (D10).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class TemporaryReceiptStoreTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int Owner = 1;

    private const int Other = 2;

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"expenses-temp-receipts-{Guid.NewGuid():n}");

    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        _services = postgres.Services(("TemporaryReceipts:RootPath", _root));

        return postgres.Migrate();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Save_returns_a_fresh_key_on_every_call()
    {
        byte[] bytes = Jpeg(0x11);

        var first = await Store.Save(Owner, bytes);
        var second = await Store.Save(Owner, bytes);

        Assert.NotEqual(first.Key, second.Key);
    }

    [Fact]
    public async Task Saved_bytes_are_read_back()
    {
        byte[] bytes = Jpeg(0x01);

        var capture = await Store.Save(Owner, bytes);

        Assert.Equal(bytes, await Store.Read(Owner, capture.Key));
    }

    [Fact]
    public async Task Reading_an_unknown_key_is_absence()
    {
        Assert.Null(await Store.Read(Owner, Guid.NewGuid()));
    }

    [Fact]
    public async Task Deleting_removes_the_file()
    {
        var capture = await Store.Save(Owner, Jpeg(0x09));

        await Store.Delete(Owner, capture.Key);

        Assert.Null(await Store.Read(Owner, capture.Key));
    }

    [Fact]
    public async Task Deleting_an_already_missing_key_is_not_an_error()
    {
        await Store.Delete(Owner, Guid.NewGuid());
    }

    [Fact]
    public async Task ListOlderThan_returns_only_stale_entries()
    {
        var stale = await Store.Save(Owner, Jpeg(0x21));
        File.SetLastWriteTimeUtc(PathOf(stale.Key), DateTime.UtcNow.AddDays(-2));

        var othersStale = await Store.Save(Other, Jpeg(0x23));
        File.SetLastWriteTimeUtc(PathOf(othersStale.Key), DateTime.UtcNow.AddDays(-2));

        var fresh = await Store.Save(Owner, Jpeg(0x22));

        var older = await Store.ListOlderThan(DateTimeOffset.UtcNow.AddDays(-1));

        Assert.Contains(new StaleCapture(Owner, stale.Key), older);
        Assert.Contains(new StaleCapture(Other, othersStale.Key), older);
        Assert.DoesNotContain(older, capture => capture.Key == fresh.Key);
    }

    [Fact]
    public async Task A_capture_is_kept_under_its_owners_directory()
    {
        var capture = await Store.Save(Owner, Jpeg(0x31));

        Assert.Equal(Path.Combine(_root, Owner.ToString(System.Globalization.CultureInfo.InvariantCulture)), Path.GetDirectoryName(PathOf(capture.Key)));
    }

    [Fact]
    public async Task Another_owner_cannot_read_a_capture()
    {
        var capture = await Store.Save(Owner, Jpeg(0x32));

        Assert.Null(await Store.Read(Other, capture.Key));
        Assert.NotNull(await Store.Read(Owner, capture.Key));
    }

    [Fact]
    public async Task Another_owner_cannot_delete_a_capture()
    {
        var capture = await Store.Save(Owner, Jpeg(0x33));

        await Store.Delete(Other, capture.Key);

        Assert.NotNull(await Store.Read(Owner, capture.Key));
    }

    [Fact]
    public async Task A_capture_staged_before_owners_existed_is_swept_under_no_owner()
    {
        var key = Guid.NewGuid();
        string legacy = Path.Combine(_root, $"{key:n}.jpg");
        await File.WriteAllBytesAsync(legacy, Jpeg(0x34));
        File.SetLastWriteTimeUtc(legacy, DateTime.UtcNow.AddDays(-2));

        var older = await Store.ListOlderThan(DateTimeOffset.UtcNow.AddDays(-1));
        Assert.Contains(new StaleCapture(StaleCapture.NoOwner, key), older);

        await Store.Delete(StaleCapture.NoOwner, key);
        Assert.False(File.Exists(legacy));
    }

    private ITemporaryReceiptStore Store => _services.GetRequiredService<ITemporaryReceiptStore>();

    private string PathOf(Guid key)
        => Directory.GetFiles(_root, $"{key:n}*", SearchOption.AllDirectories).Single();

    private static byte[] Jpeg(byte seed) => [0xFF, 0xD8, 0xFF, 0xE0, seed, 0x4A, 0x46, 0x49, 0x46];
}
