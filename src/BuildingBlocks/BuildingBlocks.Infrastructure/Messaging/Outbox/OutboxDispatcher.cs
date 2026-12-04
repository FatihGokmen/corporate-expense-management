using System.Text.Json;
using BuildingBlocks.Application.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Publishes pending outbox rows in three short steps, so no database lock is held while talking to RabbitMQ:
/// <list type="number">
/// <item>Claim a batch in a short transaction (<c>FOR UPDATE SKIP LOCKED</c>) by writing a lock id and expiry.</item>
/// <item>Publish the claimed messages outside any transaction.</item>
/// <item>Record each result, only if the claim is still ours.</item>
/// </list>
/// Several instances can run side by side; a claim left behind by a crashed instance expires and is taken over.
/// </summary>
public sealed partial class OutboxDispatcher<TContext>(
    IServiceScopeFactory scopeFactory,
    IMessagePublisher publisher,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcher<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    private const int MaxErrorLength = 2000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var dispatched = 0;
            try
            {
                dispatched = await DispatchPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogDispatchFailed(logger, ex);
            }

            if (dispatched < options.Value.BatchSize)
            {
                await Task.Delay(options.Value.PollInterval, timeProvider, stoppingToken);
            }
        }
    }

    /// <summary>Publishes one batch and returns how many messages were sent.</summary>
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();

        var lockId = Guid.NewGuid();
        var batch = await ClaimBatchAsync(context, lockId, cancellationToken);

        var sent = 0;
        foreach (var message in batch)
        {
            if (await TryPublishAsync(message, cancellationToken))
            {
                await MarkProcessedAsync(context, message.Id, lockId, cancellationToken);
                sent++;
            }
            else
            {
                await RecordFailureAsync(context, message, lockId, cancellationToken);
            }
        }

        return sent;
    }

    private async Task<List<OutboxMessage>> ClaimBatchAsync(TContext context, Guid lockId, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var batch = await context.Set<OutboxMessage>()
            .FromSql($"""
                SELECT * FROM outbox_messages
                WHERE processed_at IS NULL
                  AND attempts < {settings.MaxAttempts}
                  AND (locked_until IS NULL OR locked_until < {now})
                ORDER BY occurred_at
                LIMIT {settings.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        foreach (var message in batch)
        {
            message.LockId = lockId;
            message.LockedUntil = now + settings.LockDuration;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return batch;
    }

    private async Task<bool> TryPublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            using var payload = JsonDocument.Parse(message.Payload);
            var envelope = new MessageEnvelope(
                message.Id,
                message.Type,
                message.OccurredAt,
                message.TenantId,
                message.CorrelationId,
                payload.RootElement.Clone());

            await publisher.PublishAsync(message.Exchange, message.RoutingKey, envelope, cancellationToken);
            LogPublished(logger, message.Type, message.Id, message.CorrelationId);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            message.LastError = ex.Message.Length <= MaxErrorLength ? ex.Message : ex.Message[..MaxErrorLength];
            if (message.Attempts + 1 >= options.Value.MaxAttempts)
            {
                LogGaveUp(logger, ex, message.Type, message.Id, message.Attempts + 1);
            }
            else
            {
                LogPublishFailed(logger, ex, message.Type, message.Id, message.Attempts + 1);
            }

            return false;
        }
    }

    private Task<int> MarkProcessedAsync(TContext context, Guid id, Guid lockId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return context.Set<OutboxMessage>()
            .Where(m => m.Id == id && m.LockId == lockId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(m => m.ProcessedAt, now)
                    .SetProperty(m => m.LockId, (Guid?)null)
                    .SetProperty(m => m.LockedUntil, (DateTime?)null),
                cancellationToken);
    }

    private static Task<int> RecordFailureAsync(TContext context, OutboxMessage message, Guid lockId, CancellationToken cancellationToken) =>
        context.Set<OutboxMessage>()
            .Where(m => m.Id == message.Id && m.LockId == lockId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(m => m.Attempts, m => m.Attempts + 1)
                    .SetProperty(m => m.LastError, message.LastError)
                    .SetProperty(m => m.LockId, (Guid?)null)
                    .SetProperty(m => m.LockedUntil, (DateTime?)null),
                cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Published {MessageType} {MessageId} (correlation {CorrelationId})")]
    private static partial void LogPublished(ILogger logger, string messageType, Guid messageId, string? correlationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing {MessageType} {MessageId} failed, attempt {Attempt}")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, string messageType, Guid messageId, int attempt);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Giving up on {MessageType} {MessageId} after {Attempt} attempts; the outbox row needs manual attention")]
    private static partial void LogGaveUp(ILogger logger, Exception exception, string messageType, Guid messageId, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox dispatch cycle failed")]
    private static partial void LogDispatchFailed(ILogger logger, Exception exception);
}
