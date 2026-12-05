using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Domain;
using Identity.Domain.Tenants;
using Identity.Domain.Users;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Tests.Persistence;

public class UserRolePersistenceTests(IdentityDatabaseFixture database) : IClassFixture<IdentityDatabaseFixture>
{
    private async Task<Guid> CreateTenantAsync()
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var tenant = Tenant.Create("Tenant " + Guid.NewGuid().ToString("N")[..6], "t-" + Guid.NewGuid().ToString("N")[..10]);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private AsyncServiceScope ScopeFor(Guid tenantId, Guid? actorId = null)
    {
        var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        scope.ServiceProvider.GetRequiredService<TestCurrentUser>().UserId = actorId;
        return scope;
    }

    private async Task<Guid> AddUserAsync(Guid tenantId, params string[] roles)
    {
        await using var scope = ScopeFor(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = User.Create($"{Guid.NewGuid():N}@demo.com", "Role Test", "hash", roles);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task ChangeRolesAsync(Guid tenantId, Guid userId, Guid? actorId, params string[] roles)
    {
        await using var scope = ScopeFor(tenantId, actorId);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        user.SetRoles(roles);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Roles_are_stored_with_the_tenant_of_the_user()
    {
        var tenant = await CreateTenantAsync();
        var userId = await AddUserAsync(tenant, Roles.Hr, Roles.Personnel);

        await using var check = ScopeFor(tenant);
        var rows = await check.ServiceProvider.GetRequiredService<IdentityDbContext>().Set<UserRole>()
            .Where(r => r.UserId == userId)
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(tenant, r.TenantId));
    }

    [Fact]
    public async Task Roles_of_another_tenant_are_not_visible()
    {
        var tenantA = await CreateTenantAsync();
        var tenantB = await CreateTenantAsync();
        var userId = await AddUserAsync(tenantA, Roles.Admin);

        await using var check = ScopeFor(tenantB);
        var visible = await check.ServiceProvider.GetRequiredService<IdentityDbContext>().Set<UserRole>()
            .CountAsync(r => r.UserId == userId);

        Assert.Equal(0, visible);
    }

    [Fact]
    public async Task Removed_role_is_soft_deleted_instead_of_removed()
    {
        var tenant = await CreateTenantAsync();
        var actor = Guid.NewGuid();
        var userId = await AddUserAsync(tenant, Roles.Hr, Roles.Personnel);

        await ChangeRolesAsync(tenant, userId, actor, Roles.Personnel);

        await using var check = ScopeFor(tenant);
        var db = check.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var removed = await db.Set<UserRole>()
            .IgnoreQueryFilters([IdentityDbContext.SoftDeleteFilter])
            .SingleAsync(r => r.UserId == userId && r.Role == Roles.Hr);
        Assert.True(removed.IsDeleted);
        Assert.NotNull(removed.DeletedAt);
        Assert.Equal(actor, removed.DeletedBy);

        var user = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.Equal([Roles.Personnel], user.RoleNames);
    }

    [Fact]
    public async Task Role_can_be_given_back_after_it_was_removed()
    {
        var tenant = await CreateTenantAsync();
        var userId = await AddUserAsync(tenant, Roles.Hr, Roles.Personnel);
        await ChangeRolesAsync(tenant, userId, null, Roles.Personnel);

        await ChangeRolesAsync(tenant, userId, null, Roles.Hr, Roles.Personnel);

        await using var check = ScopeFor(tenant);
        var user = await check.ServiceProvider.GetRequiredService<IdentityDbContext>().Users.SingleAsync(u => u.Id == userId);
        Assert.Equal([Roles.Hr, Roles.Personnel], user.RoleNames);
    }
}
