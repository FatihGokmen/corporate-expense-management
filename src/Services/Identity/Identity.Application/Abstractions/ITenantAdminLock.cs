namespace Identity.Application.Abstractions;

/// <summary>
/// Serialises the user changes of one tenant that depend on how many Admins it has. Without it, two Admins
/// demoting each other at the same moment would both see "another Admin remains" and leave none.
/// </summary>
public interface ITenantAdminLock
{
    /// <summary>Starts a transaction holding the lock of the current tenant until it ends.</summary>
    Task<ILockedTransaction> AcquireAsync(CancellationToken cancellationToken);
}

public interface ILockedTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}
