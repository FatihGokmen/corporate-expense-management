namespace Identity.Application.Abstractions;

/// <summary>Ends a user's sessions: refresh tokens issued earlier stop working.</summary>
public interface IUserSessionRevoker
{
    Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken);
}
