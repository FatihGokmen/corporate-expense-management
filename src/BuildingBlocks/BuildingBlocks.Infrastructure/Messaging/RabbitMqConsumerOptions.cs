namespace BuildingBlocks.Infrastructure.Messaging;

public sealed class RabbitMqConsumerOptions
{
    public const string SectionName = "RabbitMq:Consumer";

    /// <summary>The queue is declared by the broker definitions; the consumer only reads from it.</summary>
    public string QueueName { get; set; } = string.Empty;

    public ushort PrefetchCount { get; set; } = 10;

    /// <summary>Retries after the first failure, before the message goes to the dead letter queue.</summary>
    public int MaxRetryAttempts { get; set; } = 3;

    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(5);
}
