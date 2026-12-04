namespace BuildingBlocks.Application.Abstractions;

public interface ICurrentUser
{
    /// <summary>Null for anonymous calls and service-to-service tokens.</summary>
    Guid? UserId { get; }

    string? Name { get; }

    IReadOnlySet<string> Roles { get; }

    /// <summary>True when the caller is another service using client credentials.</summary>
    bool IsService { get; }

    bool IsInRole(string role);
}
