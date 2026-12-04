using BuildingBlocks.Application.Abstractions;
using Identity.Domain;
using Identity.Domain.Tenants;
using Identity.Domain.Users;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Tests.Persistence;

public class UserPersistenceTests(IdentityDatabaseFixture database) : IClassFixture<IdentityDatabaseFixture>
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

    private async Task<User> AddUserAsync(Guid tenantId, string email)
    {
        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = User.Create(email, "Test User", "hash", [IdentityRoles.Personnel]);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Same_email_allowed_in_different_tenants()
    {
        var tenantA = await CreateTenantAsync();
        var tenantB = await CreateTenantAsync();

        var userA = await AddUserAsync(tenantA, "admin@demo.com");
        var userB = await AddUserAsync(tenantB, "admin@demo.com");

        Assert.NotEqual(userA.Id, userB.Id);
    }

    [Fact]
    public async Task Same_email_rejected_in_same_tenant()
    {
        var tenant = await CreateTenantAsync();
        await AddUserAsync(tenant, "hr@demo.com");

        await Assert.ThrowsAsync<DbUpdateException>(() => AddUserAsync(tenant, "HR@demo.com"));
    }

    [Fact]
    public async Task Email_of_deleted_user_can_be_reused()
    {
        var tenant = await CreateTenantAsync();
        var original = await AddUserAsync(tenant, "leaver@demo.com");

        await using (var scope = database.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.Users.Remove(await db.Users.SingleAsync(u => u.Id == original.Id));
            await db.SaveChangesAsync();
        }

        var replacement = await AddUserAsync(tenant, "leaver@demo.com");

        Assert.NotEqual(original.Id, replacement.Id);

        await using var check = database.CreateScope();
        check.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
        var deleted = await check.ServiceProvider.GetRequiredService<IdentityDbContext>().Users
            .IgnoreQueryFilters([IdentityDbContext.SoftDeleteFilter])
            .SingleAsync(u => u.Id == original.Id);
        Assert.True(deleted.IsDeleted);
        Assert.Equal([IdentityRoles.Personnel], deleted.RoleNames);
    }

    [Fact]
    public async Task User_roles_are_persisted()
    {
        var tenant = await CreateTenantAsync();
        Guid userId;

        await using (var scope = database.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var user = User.Create("lead@demo.com", "Team Lead", "hash", [IdentityRoles.Hr, IdentityRoles.Admin]);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            userId = user.Id;
        }

        await using var check = database.CreateScope();
        check.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
        var users = check.ServiceProvider.GetRequiredService<Identity.Application.Abstractions.IUserRepository>();
        var loaded = await users.GetByIdAsync(userId, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal([IdentityRoles.Admin, IdentityRoles.Hr], loaded.RoleNames);
    }

    [Fact]
    public async Task Seeding_twice_does_not_duplicate_and_creates_same_emails_in_both_tenants()
    {
        await using (var scope = database.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(CancellationToken.None);
        }

        await using (var scope = database.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(CancellationToken.None);
        }

        await using var check = database.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var seededTenants = await db.Tenants.Where(t => t.Id == SeedIds.AcmeTenant || t.Id == SeedIds.GlobexTenant).CountAsync();
        var seededUsers = await db.Users
            .IgnoreQueryFilters()
            .Where(u => u.TenantId == SeedIds.AcmeTenant || u.TenantId == SeedIds.GlobexTenant)
            .ToListAsync();

        Assert.Equal(2, seededTenants);
        Assert.Equal(10, seededUsers.Count);
        Assert.Equal(2, seededUsers.Count(u => u.NormalizedEmail == "ADMIN@DEMO.COM"));
    }
}
