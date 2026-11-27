using ClaimsPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClaimsPlatform.Infrastructure.Messaging;

public sealed record OutboxBatchResult(int Published, int Failed, int Remaining);

/// <summary>
/// One dispatch pass over the outbox (D9, §9.1). Unpublished rows are read in a bounded batch, oldest first, and each is
/// published, then marked <c>ProcessedAt</c> only after the broker acknowledges it.
/// On the first failure the row records <c>Attempts</c>/<c>LastError</c> and the pass <b>stops</b>, so later events are not
/// published ahead of an earlier one (preserves order; head-of-line blocking is the documented trade-off).
/// Delivery is at-least-once: a crash between acknowledgement and the ProcessedAt save republishes that event, which
/// consumers de-duplicate by <c>eventId</c>.
/// </summary>
public sealed class OutboxProcessor(AppDbContext db, IIntegrationEventPublisher publisher, MessagingOptions options, TimeProvider clock, ILogger<OutboxProcessor> logger)
{
    public const int MaxErrorLength = 500;

    public async Task<OutboxBatchResult> ProcessBatchAsync(CancellationToken ct)
    {
        var batch = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.OccurredAt).ThenBy(m => m.Id)
            .Take(Math.Clamp(options.Dispatcher.BatchSize, 1, 500))
            .ToListAsync(ct);

        var published = 0;
        foreach (var message in batch)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await publisher.PublishAsync(message, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw; // shutdown: the row stays pending and will be retried on the next start
            }
            catch (Exception ex)
            {
                message.Attempts++;
                message.LastError = Truncate($"{ex.GetType().Name}: {ex.Message}");
                await db.SaveChangesAsync(CancellationToken.None);
                // Log identifiers only; payloads (policy numbers, amounts, explanations) are never logged.
                logger.LogWarning("Outbox publish failed for event {EventId} ({EventType}), attempt {Attempts}; pass stopped to preserve order.",
                    message.Id, message.EventType, message.Attempts);
                return new OutboxBatchResult(published, 1, await PendingAsync());
            }

            message.ProcessedAt = clock.GetUtcNow().UtcDateTime;
            message.LastError = null;
            await db.SaveChangesAsync(CancellationToken.None); // mark immediately: a later failure must not undo it
            published++;
            logger.LogDebug("Published event {EventId} ({EventType}).", message.Id, message.EventType);
        }
        return new OutboxBatchResult(published, 0, await PendingAsync());
    }

    private Task<int> PendingAsync() => db.OutboxMessages.CountAsync(m => m.ProcessedAt == null);

    private static string Truncate(string s) => s.Length <= MaxErrorLength ? s : s[..MaxErrorLength];
}
