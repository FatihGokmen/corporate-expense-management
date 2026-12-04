using System.Text.Json;
using BuildingBlocks.Application.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Publishes pending outbox rows. Rows are locked with FOR UPDATE SKIP LOCKED, so several instances
/// of the service can run the dispatcher without sending the same message twice.
/// </summary>
public sealed partial class OutboxDispatcher<TContext>(
    IServiceScopeFactory scopeFactory,
    IMessagePublisher publisher,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcher<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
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
        var settings = options.Value;

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var batch = await context.Set<OutboxMessage>()
            .FromSql($"""
                SELECT * FROM outbox_messages
                WHERE processed_at IS NULL AND attempts < {settings.MaxAttempts}
                ORDER BY occurred_at
                LIMIT {settings.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        var sent = 0;
        foreach (var message in batch)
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

                message.ProcessedAt = timeProvider.GetUtcNow().UtcDateTime;
                sent++;
                LogPublished(logger, message.Type, message.Id, message.CorrelationId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = Truncate(ex.Message, 2000);
                LogPublishFailed(logger, ex, message.Type, message.Id, message.Attempts);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return sent;
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    [LoggerMessage(Level = LogLevel.Information, Message = "Published {MessageType} {MessageId} (correlation {CorrelationId})")]
    private static partial void LogPublished(ILogger logger, string messageType, Guid messageId, string? correlationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing {MessageType} {MessageId} failed, attempt {Attempt}")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, string messageType, Guid messageId, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox dispatch cycle failed")]
    private static partial void LogDispatchFailed(ILogger logger, Exception exception);
}
