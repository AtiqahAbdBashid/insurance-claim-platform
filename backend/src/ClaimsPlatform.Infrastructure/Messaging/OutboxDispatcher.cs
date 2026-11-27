using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClaimsPlatform.Infrastructure.Messaging;

/// <summary>
/// Background loop calling <see cref="OutboxProcessor"/> (milestone 5, D38). Healthy: one batch per poll interval
/// (drains immediately while full batches remain). Failing: exponential backoff, capped at MaxBackoffSeconds, so a broker
/// outage never becomes a tight retry loop. It stops promptly on host shutdown (cancellation), leaving unpublished rows in
/// the outbox. Assumes a <b>single dispatcher instance</b> (see ARCHITECTURE.md §9.1).
/// </summary>
public sealed class OutboxDispatcher(IServiceScopeFactory scopes, MessagingOptions options, ILogger<OutboxDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Outbox dispatcher started (provider {Provider}, topic {Topic}, batch {Batch}).",
            options.Provider, options.Kafka.Topic, options.Dispatcher.BatchSize);
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var drainAgain = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(stoppingToken);
                failures = result.Failed > 0 ? failures + 1 : 0;
                drainAgain = result.Failed == 0 && result.Published > 0 && result.Remaining > 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                failures++;
                logger.LogError("Outbox dispatch pass failed ({ExceptionType}); retrying with backoff.", ex.GetType().Name);
            }

            if (drainAgain) continue;
            try { await Task.Delay(options.Dispatcher.NextDelay(failures), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
        logger.LogInformation("Outbox dispatcher stopped; unpublished events remain in the outbox.");
    }
}
