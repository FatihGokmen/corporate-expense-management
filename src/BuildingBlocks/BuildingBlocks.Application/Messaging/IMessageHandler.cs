namespace BuildingBlocks.Application.Messaging;

/// <summary>
/// Handles one integration message type. The consumer has already set the tenant and correlation id
/// of the message on the current scope and guarantees a message id is handled only once.
/// </summary>
public interface IMessageHandler
{
    /// <summary>Matches <see cref="MessageEnvelope.Type"/>.</summary>
    string MessageType { get; }

    Task HandleAsync(MessageEnvelope message, CancellationToken cancellationToken);
}
