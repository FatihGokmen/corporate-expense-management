using BuildingBlocks.Domain;
using BuildingBlocks.Application.Abstractions;
using Identity.Application.Abstractions;
using Identity.Application.Users;
using Identity.Domain;
using Identity.Domain.Tenants;
using Identity.Domain.Users;
using Identity.Infrastructure.Persistence;
using BuildingBlocks.Application.Exceptions;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Tests.Persistence;

public class UserConcurrencyAndSearchTests(IdentityDatabaseFixture database) : IClassFixture<IdentityDatabaseFixture>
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

    private async Task<User> AddUserAsync(Guid tenantId, string email, string fullName = "Test User")
    {
        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = User.Create(email, fullName, "hash", [Roles.Personnel]);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Concurrent_failed_logins_do_not_silently_overwrite_each_other()
    {
        var tenant = await CreateTenantAsync();
        var user = await AddUserAsync(tenant, "race@demo.com");

        await using var first = database.CreateScope();
        await using var second = database.CreateScope();
        first.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
        second.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
        var firstCopy = await first.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(user.Id, CancellationToken.None);
        var secondCopy = await second.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(user.Id, CancellationToken.None);

        firstCopy!.RegisterFailedLogin(DateTime.UtcNow);
        secondCopy!.RegisterFailedLogin(DateTime.UtcNow);
        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Search_treats_like_wildcards_as_plain_text()
    {
        var tenant = await CreateTenantAsync();
        await AddUserAsync(tenant, "a_b@demo.com", "Underscore User");
        await AddUserAsync(tenant, "axb@demo.com", "Other User");
        await AddUserAsync(tenant, "percent@demo.com", "100% User");

        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();

        var underscore = await users.ListAsync(new UserListQuery(Search: "a_b"), CancellationToken.None);
        var percent = await users.ListAsync(new UserListQuery(Search: "%"), CancellationToken.None);

        Assert.Equal("a_b@demo.com", Assert.Single(underscore.Items).Email);
        Assert.Equal("percent@demo.com", Assert.Single(percent.Items).Email);
    }
}
