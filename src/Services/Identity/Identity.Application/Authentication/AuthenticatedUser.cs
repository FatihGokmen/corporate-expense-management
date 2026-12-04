namespace Identity.Application.Authentication;

public sealed record AuthenticatedUser(
    Guid UserId,
    Guid TenantId,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles);
