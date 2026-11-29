namespace Expenses.Infrastructure.Search;

internal sealed class EmbeddingSweepOptions
{
    /// <summary>
    /// Whether this host sweeps at all. Off unless a host's configuration turns it on, and only the
    /// API's does, for the same reason only the API migrates: two hosts sweeping one database would
    /// embed the same texts twice (D5, D15).
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>How long after one pass the next starts. The first pass runs at startup.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);
}
