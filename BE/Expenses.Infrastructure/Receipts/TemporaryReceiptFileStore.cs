using System.Globalization;
using Expenses.Application.Interfaces;

namespace Expenses.Infrastructure.Receipts;

/// <summary>
/// Captured bytes held under a GUID-keyed filename, in the directory of the user who captured them,
/// until confirmed or swept away (add-users D10). No content addressing and no deduplication: a temporary file is deleted within a
/// day regardless of whether its bytes match another temporary file, and two captures of identical
/// bytes must never collide while one is still being confirmed.
/// </summary>
internal sealed class TemporaryReceiptFileStore(TemporaryReceiptStoreOptions options) : ITemporaryReceiptStore
{
    /// <summary>Fails loudly at startup rather than at the first capture, mirroring the permanent store.</summary>
    public static void Verify(TemporaryReceiptStoreOptions options)
    {
        string root = options.RootPath;

        try
        {
            Directory.CreateDirectory(root);

            string probe = Path.Combine(root, $".write-probe-{Environment.ProcessId}");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The temporary receipt store at '{root}' is missing or cannot be written to. Captured images "
                + "wait here until confirmed, so the ledger will not start without it.",
                exception);
        }
    }

    /// <summary>Written under the owner's own directory, <c>{root}/{ownerId}/{key}.{ext}</c> (add-users D10).</summary>
    public async Task<TemporaryCapture> Save(int ownerId, byte[] content, CancellationToken cancellationToken = default)
    {
        string contentType = ReceiptContent.Validate(content);

        var key = Guid.NewGuid();
        string directory = DirectoryOf(ownerId);
        Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(Path.Combine(directory, $"{key:n}{Extension(contentType)}"), content, cancellationToken);

        return new TemporaryCapture(key, contentType);
    }

    /// <summary>Looked for under the owner's directory only, so another user's key is not found.</summary>
    public async Task<byte[]?> Read(int ownerId, Guid key, CancellationToken cancellationToken = default)
    {
        string? path = PathFor(ownerId, key);

        return path is null ? null : await File.ReadAllBytesAsync(path, cancellationToken);
    }

    public Task Delete(int ownerId, Guid key, CancellationToken cancellationToken = default)
    {
        string? path = PathFor(ownerId, key);
        if (path is not null)
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Every owner's directory, and the root itself for captures staged before owners existed, which
    /// are listed under <see cref="StaleCapture.NoOwner"/>.
    /// </summary>
    public Task<IReadOnlyList<StaleCapture>> ListOlderThan(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(options.RootPath))
        {
            return Task.FromResult<IReadOnlyList<StaleCapture>>([]);
        }

        var owners = Directory.EnumerateDirectories(options.RootPath)
            .Select(directory => int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out int owner)
                ? owner
                : (int?)null)
            .OfType<int>()
            .Prepend(StaleCapture.NoOwner);

        var stale = owners
            .SelectMany(owner => Directory.EnumerateFiles(DirectoryOf(owner))
                .Where(path => File.GetLastWriteTimeUtc(path) < cutoff.UtcDateTime)
                .Select(path => KeyOf(Path.GetFileNameWithoutExtension(path)))
                .OfType<Guid>()
                .Select(key => new StaleCapture(owner, key)))
            .ToList();

        return Task.FromResult<IReadOnlyList<StaleCapture>>(stale);
    }

    /// <summary>
    /// A user's captures live in a directory named by their identifier. <see cref="StaleCapture.NoOwner"/>
    /// is the root itself, where every capture was written before captures had owners.
    /// </summary>
    private string DirectoryOf(int ownerId) => ownerId == StaleCapture.NoOwner
        ? options.RootPath
        : Path.Combine(options.RootPath, ownerId.ToString(CultureInfo.InvariantCulture));

    /// <summary>The extension carries no meaning beyond a human glancing at the directory.</summary>
    private static string Extension(string contentType) => contentType switch
    {
        ReceiptContent.Jpeg => ".jpg",
        ReceiptContent.Png => ".png",
        ReceiptContent.WebP => ".webp",
        ReceiptContent.Heic => ".heic",
        ReceiptContent.Pdf => ".pdf",
        _ => ".bin",
    };

    private string? PathFor(int ownerId, Guid key)
    {
        string directory = DirectoryOf(ownerId);

        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, $"{key:n}.*").FirstOrDefault()
            : null;
    }

    private static Guid? KeyOf(string fileNameWithoutExtension)
        => Guid.TryParse(fileNameWithoutExtension, out var key) ? key : null;
}
