using BuildingBlocks.Domain;

namespace Identity.Domain.Users;

public sealed class UserRole : TenantChildEntity
{
    private UserRole()
    {
        Role = string.Empty;
    }

    internal UserRole(Guid userId, Guid tenantId, string role)
    {
        UserId = userId;
        Role = role;
        if (tenantId != Guid.Empty)
        {
            AssignTenant(tenantId);
        }
    }

    public Guid UserId { get; private set; }

    public string Role { get; private set; }

    internal void Revoke() => MarkRemoved();

    internal void Grant() => Restore();
}
