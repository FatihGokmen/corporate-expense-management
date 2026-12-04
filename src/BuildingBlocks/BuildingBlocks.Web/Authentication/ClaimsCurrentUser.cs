using BuildingBlocks.Application.Abstractions;
using Microsoft.AspNetCore.Http;

namespace BuildingBlocks.Web.Authentication;

public sealed class ClaimsCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public Guid? UserId => Principal?.FindGuid(PlatformClaims.Subject);

    public string? Name => Principal?.FindFirst(PlatformClaims.Name)?.Value;

    public IReadOnlySet<string> Roles =>
        Principal?.FindAll(PlatformClaims.Role).Select(c => c.Value).ToHashSet(StringComparer.Ordinal)
        ?? [];

    public bool IsService => Principal?.IsInternalService() == true;

    public bool IsInRole(string role) => Roles.Contains(role);
}
