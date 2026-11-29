using Expenses.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Expenses.Infrastructure.Search;

/// <summary>
/// Makes recorded text searchable by meaning, in the background and never on the write path (D5 of
/// add-semantic-expense-search). Each pass is one <see cref="ISearchIndex.Refresh"/>; the sweep adds
/// only the timer and the rule that a failed pass never stops the next one. Like
/// <see cref="Receipts.OrphanCaptureSweep"/>, it decides one thing.
/// </summary>
internal sealed class EmbeddingSweep(
    IServiceScopeFactory scopes,
    IEmbedder embedder,
    EmbeddingSweepOptions options,
    ILogger<EmbeddingSweep> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The embedder already warned once at startup that the model is missing, and it cannot
        // appear without a restart, so there is nothing for a timer to wait for.
        if (!options.Enabled || !embedder.IsAvailable)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Interval);

        do
        {
            await SweepOnce(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SweepOnce(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            int embedded = await scope.ServiceProvider.GetRequiredService<ISearchIndex>().Refresh(cancellationToken);

            if (embedded > 0)
            {
                logger.LogInformation("Embedded {Count} texts for {Model}.", embedded, embedder.Model);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Text not yet embedded is still found by spelling, so a failed pass costs only time,
            // and the next one retries everything this one missed.
            logger.LogError(exception, "The embedding sweep failed.");
        }
    }
}
