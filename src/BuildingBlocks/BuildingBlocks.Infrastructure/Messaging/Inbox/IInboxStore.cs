namespace BuildingBlocks.Infrastructure.Messaging.Inbox;

public interface IInboxStore
{
    /// <summary>
    /// Claims the message for this consumer. Returns null when it was already handled or another consumer
    /// is handling it; otherwise a handle that must be completed once the handler succeeded.
    /// </summary>
    Task<IInboxEntry?> TryBeginAsync(Guid messageId, string type, CancellationToken cancellationToken);
}

/// <summary>
/// A claimed message. Disposing without <see cref="CompleteAsync"/> releases the claim so the message can be handled again.
/// </summary>
public interface IInboxEntry : IAsyncDisposable
{
    Task CompleteAsync(CancellationToken cancellationToken);
}
