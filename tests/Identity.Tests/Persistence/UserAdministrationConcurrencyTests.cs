using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using BuildingBlocks.Domain;
using Identity.Application.Abstractions;
using Identity.Application.Users;
using Identity.Domain;
using Identity.Domain.Tenants;
using Identity.Domain.Users;
using Identity.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Tests.Persistence;

public class UserAdministrationConcurrencyTests(IdentityDatabaseFixture database) : IClassFixture<IdentityDatabaseFixture>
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

    private async Task<User> AddUserAsync(Guid tenantId, string role, Action<User>? change = null)
    {
        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = User.Create($"{Guid.NewGuid():N}@demo.com", "Test User", "hash", [role]);
        change?.Invoke(user);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private AsyncServiceScope ScopeFor(Guid tenantId, Guid callerId)
    {
        var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        scope.ServiceProvider.GetRequiredService<TestCurrentUser>().UserId = callerId;
        return scope;
    }

    private async Task<int> RemainingAdminsAsync(Guid tenantId)
    {
        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        var users = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .ListAsync(new UserListQuery(Role: IdentityRoles.Admin), CancellationToken.None);
        return users.Items.Count;
    }

    [Fact]
    public async Task Two_admins_removing_each_others_admin_role_at_once_leave_one_admin()
    {
        for (var round = 0; round < 5; round++)
        {
            var tenant = await CreateTenantAsync();
            var first = await AddUserAsync(tenant, IdentityRoles.Admin);
            var second = await AddUserAsync(tenant, IdentityRoles.Admin);

            await using var firstScope = ScopeFor(tenant, first.Id);
            await using var secondScope = ScopeFor(tenant, second.Id);
            var demote = new SetRolesRequest([IdentityRoles.Personnel]);

            var results = await Task.WhenAll(
                Run(() => firstScope.ServiceProvider.GetRequiredService<IUserService>().SetRolesAsync(second.Id, demote, CancellationToken.None)),
                Run(() => secondScope.ServiceProvider.GetRequiredService<IUserService>().SetRolesAsync(first.Id, demote, CancellationToken.None)));

            Assert.Equal(1, await RemainingAdminsAsync(tenant));
            Assert.Single(results, succeeded => succeeded);
        }
    }

    [Fact]
    public async Task Locked_out_admin_does_not_count_as_active()
    {
        var tenant = await CreateTenantAsync();
        await AddUserAsync(tenant, IdentityRoles.Admin);
        await AddUserAsync(tenant, IdentityRoles.Admin, user =>
        {
            for (var i = 0; i < User.MaxFailedLoginAttempts; i++)
            {
                user.RegisterFailedLogin(DateTime.UtcNow);
            }
        });

        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);

        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .CountActiveAdminsAsync(DateTime.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task Duplicate_email_detected_by_the_database_is_reported_as_email_taken()
    {
        var tenant = await CreateTenantAsync();
        var existing = await AddUserAsync(tenant, IdentityRoles.Personnel);

        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
        await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .AddAsync(User.Create(existing.Email, "Second", "hash", [IdentityRoles.Personnel]), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal(IdentityErrors.EmailTaken, ex.Code);
    }

    private static async Task<bool> Run(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (ex is DomainException or ForbiddenException)
        {
            // Rejected: either "last Admin" or, after waiting for the lock, "you are no longer an Admin".
            return false;
        }
    }
}
