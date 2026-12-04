namespace BuildingBlocks.Application.Messaging;

public interface IMessagePublisher
{
    /// <summary>Publishes a persistent message and returns only after the broker has confirmed it.</summary>
    Task PublishAsync(string exchange, string routingKey, MessageEnvelope message, CancellationToken cancellationToken);
}
