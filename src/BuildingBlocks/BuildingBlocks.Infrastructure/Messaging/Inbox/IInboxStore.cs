namespace BuildingBlocks.Infrastructure.Messaging.Inbox;

public interface IInboxStore
{
    /// <summary>
    /// Opens a transaction and records the message id in it. Returns null when the id was already recorded,
    /// otherwise a handle that must be committed after the handler succeeded.
    /// </summary>
    Task<IInboxEntry?> TryBeginAsync(Guid messageId, string type, CancellationToken cancellationToken);
}

public interface IInboxEntry : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}
