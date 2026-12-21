namespace Expenses.Application.Interfaces;

/// <summary>A capture old enough for the orphan sweep: whose it is, and its key (add-users D10).</summary>
public sealed record StaleCapture(int OwnerId, Guid Key)
{
    /// <summary>
    /// The owner of a capture staged before captures had owners. No user has this identifier, so such
    /// a capture can be swept but never confirmed.
    /// </summary>
    public const int NoOwner = 0;
}
