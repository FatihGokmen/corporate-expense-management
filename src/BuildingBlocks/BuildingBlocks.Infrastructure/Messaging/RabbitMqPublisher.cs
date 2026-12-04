using System.Text;
using System.Text.Json;
using BuildingBlocks.Application.Messaging;
using RabbitMQ.Client;

namespace BuildingBlocks.Infrastructure.Messaging;

/// <summary>
/// Publishes persistent JSON messages with publisher confirms enabled: PublishAsync completes only
/// when the broker has accepted the message, so the outbox never marks an unconfirmed message as sent.
/// </summary>
public sealed class RabbitMqPublisher(RabbitMqConnectionProvider connectionProvider) : IMessagePublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync(string exchange, string routingKey, MessageEnvelope message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var properties = new BasicProperties
        {
            MessageId = message.MessageId.ToString(),
            Type = message.Type,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Timestamp = new AmqpTimestamp(new DateTimeOffset(message.OccurredAt).ToUnixTimeSeconds()),
            Headers = new Dictionary<string, object?>
            {
                [MessageHeaders.TenantId] = Encoding.UTF8.GetBytes(message.TenantId.ToString()),
                [MessageHeaders.CorrelationId] = Encoding.UTF8.GetBytes(message.CorrelationId ?? string.Empty),
            },
        };

        var body = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);

        // A channel must not be used by two publishers at once.
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);
            await channel.BasicPublishAsync(exchange, routingKey, mandatory: true, properties, body, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        var connection = await connectionProvider.GetConnectionAsync(cancellationToken);
        _channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        return _channel;
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        _lock.Dispose();
    }
}
