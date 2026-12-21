namespace Expenses.Application.Interfaces;

/// <summary>
/// Where a captured image waits until it is confirmed into a purchase or swept away unconfirmed.
/// Distinct from the permanent, content-addressed <see cref="IReceiptImageStore"/>: a temporary
/// file is deleted within a day regardless of whether its bytes match another temporary file, so
/// it is keyed by a fresh <see cref="Guid"/> rather than by content, and two captures of identical
/// bytes never collide.
/// </summary>
/// <summary>A capture just written: the key that addresses it and the content type sniffed from it.</summary>
public sealed record TemporaryCapture(Guid Key, string ContentType);

/// <remarks>
/// A capture belongs to the user who made it, and only that user can read, confirm or delete it
/// (add-users D10): another user naming the key finds nothing, exactly as for a key that never existed.
/// </remarks>
public interface ITemporaryReceiptStore
{
    /// <summary>
    /// Validates and writes the bytes as the owner's, returning a key of their own, never reused and
    /// never deduplicated.
    /// </summary>
    Task<TemporaryCapture> Save(int ownerId, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>
    /// The bytes behind the owner's key, or null when the key is unknown, already swept away, or
    /// another user's.
    /// </summary>
    Task<byte[]?> Read(int ownerId, Guid key, CancellationToken cancellationToken = default);

    /// <summary>Removes the owner's capture. Safe to call for a key that no longer exists.</summary>
    Task Delete(int ownerId, Guid key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Captures of every owner written before <paramref name="cutoff"/>, for the daily orphan sweep.
    /// Captures staged before captures had owners are listed under <see cref="StaleCapture.NoOwner"/>.
    /// </summary>
    Task<IReadOnlyList<StaleCapture>> ListOlderThan(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
}
