using System.Text.Json;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Messaging;
using BuildingBlocks.Infrastructure.Messaging.Inbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace BuildingBlocks.Infrastructure.Messaging;

/// <summary>
/// Reads integration messages from one queue with manual acknowledgements.
/// <list type="bullet">
/// <item>Each message is handled in its own DI scope with the message's tenant and correlation id.</item>
/// <item>The inbox skips message ids that were already handled (at-least-once delivery becomes effectively once).</item>
/// <item>A failing handler is retried with exponential backoff; after the last attempt the message is rejected
/// without requeue and the broker moves it to the dead letter queue.</item>
/// </list>
/// </summary>
public sealed partial class RabbitMqConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqConnectionProvider _connectionProvider;
    private readonly RabbitMqConsumerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RabbitMqConsumer> _logger;
    private readonly ResiliencePipeline _retry;

    public RabbitMqConsumer(
        IServiceScopeFactory scopeFactory,
        RabbitMqConnectionProvider connectionProvider,
        IOptions<RabbitMqConsumerOptions> options,
        TimeProvider timeProvider,
        ILogger<RabbitMqConsumer> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _scopeFactory = scopeFactory;
        _connectionProvider = connectionProvider;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
        _retry = new ResiliencePipelineBuilder { TimeProvider = timeProvider }
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = _options.MaxRetryAttempts,
                Delay = _options.RetryBaseDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => ex is not OperationCanceledException),
                OnRetry = args =>
                {
                    LogRetrying(_logger, args.Outcome.Exception, args.AttemptNumber + 1, args.RetryDelay);
                    return default;
                },
            })
            .Build();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogConnectFailed(_logger, ex, _options.QueueName, _options.ReconnectDelay);
                await Task.Delay(_options.ReconnectDelay, _timeProvider, stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        var connection = await _connectionProvider.GetConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, _options.PrefetchCount, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => OnReceivedAsync(channel, delivery, stoppingToken);
        await channel.BasicConsumeAsync(_options.QueueName, autoAck: false, consumer, stoppingToken);
        LogConsuming(_logger, _options.QueueName);

        // Automatic recovery keeps the consumer alive across connection drops.
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task OnReceivedAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        var envelope = TryRead(delivery);
        if (envelope is null)
        {
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
            return;
        }

        using var logScope = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = envelope.CorrelationId,
            ["TenantId"] = envelope.TenantId,
            ["MessageId"] = envelope.MessageId,
            ["MessageType"] = envelope.Type,
        });

        try
        {
            await _retry.ExecuteAsync(ct => ProcessAsync(envelope, ct), stoppingToken);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: the message stays unacknowledged and the broker delivers it again.
        }
        catch (Exception ex)
        {
            LogDeadLettered(_logger, ex, envelope.Type, envelope.MessageId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
        }
    }

    private MessageEnvelope? TryRead(BasicDeliverEventArgs delivery)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<MessageEnvelope>(delivery.Body.Span, JsonSerializerOptions.Web);
            if (envelope is { MessageId: var id, Type.Length: > 0 } && id != Guid.Empty)
            {
                return envelope;
            }
        }
        catch (JsonException ex)
        {
            LogUnreadable(_logger, ex, delivery.BasicProperties.MessageId);
            return null;
        }

        LogUnreadable(_logger, null, delivery.BasicProperties.MessageId);
        return null;
    }

    private async ValueTask ProcessAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var handler = services.GetServices<IMessageHandler>().FirstOrDefault(h => h.MessageType == envelope.Type);
        if (handler is null)
        {
            LogNoHandler(_logger, envelope.Type, envelope.MessageId);
            return;
        }

        if (envelope.TenantId != Guid.Empty)
        {
            services.GetRequiredService<ITenantContextSetter>().SetTenant(envelope.TenantId);
        }

        services.GetRequiredService<ICorrelationContext>()
            .SetCorrelationId(envelope.CorrelationId ?? envelope.MessageId.ToString("N"));

        await using var inboxEntry = await services.GetRequiredService<IInboxStore>()
            .TryBeginAsync(envelope.MessageId, envelope.Type, cancellationToken);
        if (inboxEntry is null)
        {
            LogDuplicate(_logger, envelope.Type, envelope.MessageId);
            return;
        }

        await handler.HandleAsync(envelope, cancellationToken);
        await inboxEntry.CompleteAsync(cancellationToken);
        LogHandled(_logger, envelope.Type, envelope.MessageId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Consuming from {Queue}")]
    private static partial void LogConsuming(ILogger logger, string queue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not start consuming from {Queue}, retrying in {Delay}")]
    private static partial void LogConnectFailed(ILogger logger, Exception exception, string queue, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {MessageType} {MessageId}")]
    private static partial void LogHandled(ILogger logger, string messageType, Guid messageId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Skipped {MessageType} {MessageId}: already handled")]
    private static partial void LogDuplicate(ILogger logger, string messageType, Guid messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No handler for {MessageType} {MessageId}, message acknowledged")]
    private static partial void LogNoHandler(ILogger logger, string messageType, Guid messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Handler failed, attempt {Attempt} in {Delay}")]
    private static partial void LogRetrying(ILogger logger, Exception? exception, int attempt, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Error, Message = "Giving up on {MessageType} {MessageId}, sent to dead letter queue")]
    private static partial void LogDeadLettered(ILogger logger, Exception exception, string messageType, Guid messageId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unreadable message {MessageId} sent to dead letter queue")]
    private static partial void LogUnreadable(ILogger logger, Exception? exception, string? messageId);
}
