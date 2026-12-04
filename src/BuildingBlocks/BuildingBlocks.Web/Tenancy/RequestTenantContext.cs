using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Web.Authentication;
using Microsoft.AspNetCore.Http;

namespace BuildingBlocks.Web.Tenancy;

/// <summary>
/// Resolves the tenant of the current request.
/// <list type="bullet">
/// <item>User tokens: always the <c>tenant_id</c> claim; any <c>X-Tenant-Id</c> header is ignored.</item>
/// <item>Internal service tokens: the <c>X-Tenant-Id</c> header, because the service acts on behalf of a tenant.</item>
/// <item>Background work: the value given to <see cref="SetTenant"/>.</item>
/// </list>
/// </summary>
public sealed class RequestTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext, ITenantContextSetter
{
    private Guid? _explicitTenant;

    public Guid? TenantId => _explicitTenant ?? ResolveFromRequest();

    public Guid RequiredTenantId =>
        TenantId ?? throw new InvalidOperationException("The current operation is not bound to a tenant.");

    public void SetTenant(Guid tenantId) => _explicitTenant = tenantId;

    private Guid? ResolveFromRequest()
    {
        var context = httpContextAccessor.HttpContext;
        if (context?.User.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (context.User.IsInternalService())
        {
            return Guid.TryParse(context.Request.Headers[PlatformHeaders.TenantId], out var headerTenant)
                ? headerTenant
                : null;
        }

        return context.User.FindGuid(PlatformClaims.TenantId);
    }
}
