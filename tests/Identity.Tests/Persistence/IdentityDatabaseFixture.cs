using BuildingBlocks.Application.Abstractions;
using Identity.Application;
using Identity.Infrastructure;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Identity.Tests.Persistence;

public sealed class TestTenantContext : ITenantContext, ITenantContextSetter
{
    public Guid? TenantId { get; private set; }

    public Guid RequiredTenantId => TenantId ?? throw new InvalidOperationException("No tenant.");

    public void SetTenant(Guid tenantId) => TenantId = tenantId;
}

public sealed class TestCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public string? Name => null;

    public IReadOnlySet<string> Roles { get; } = new HashSet<string>();

    public bool IsService => false;

    public bool IsInRole(string role) => false;
}

public sealed class IdentityDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>A fresh DI scope, like one HTTP request; set the tenant through <see cref="TestTenantContext"/>.</summary>
    public AsyncServiceScope CreateScope()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<TestTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TestTenantContext>());
        services.AddScoped<ITenantContextSetter>(sp => sp.GetRequiredService<TestTenantContext>());
        services.AddScoped<TestCurrentUser>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<TestCurrentUser>());
        services.AddIdentityApplication();
        services.AddIdentityInfrastructure(_container.GetConnectionString());

        return services.BuildServiceProvider().CreateAsyncScope();
    }
}
