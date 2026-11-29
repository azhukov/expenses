using Expenses.Application.Interfaces;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Expenses.Infrastructure.Embedding;

/// <summary>
/// Readiness names whether search by meaning is available (ledger-search, "Search degrades to
/// spelling when meaning is unavailable"). Without the model every search still answers, by spelling,
/// so this is <see cref="HealthStatus.Degraded"/> and never <see cref="HealthStatus.Unhealthy"/>:
/// a degraded report is still a 200, and the host stays in rotation (D4 of
/// add-semantic-expense-search).
/// </summary>
internal sealed class EmbeddingHealthCheck(IEmbedder embedder) : IHealthCheck
{
    public const string Name = "embedding";

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
        => Task.FromResult(embedder.IsAvailable
            ? HealthCheckResult.Healthy($"Meaning search is available ({embedder.Model}).")
            : HealthCheckResult.Degraded(
                "No embedding model is loaded, so meaning search is unavailable and searches match by spelling only."));
}
