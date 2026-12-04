using BuildingBlocks.Application.Abstractions;
using Duende.IdentityServer.Stores;
using BuildingBlocks.Infrastructure.Persistence;
using BuildingBlocks.Infrastructure.Persistence.Interceptors;
using Identity.Application.Abstractions;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Persistence.Seed;
using Identity.Infrastructure.Security;
using Identity.Infrastructure.Security.Grants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Identity.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence and security services. The host provides <see cref="ITenantContext"/>,
    /// <see cref="ITenantContextSetter"/> and <see cref="ICurrentUser"/>.
    /// </summary>
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TenantGuardInterceptor>();
        services.AddScoped<SoftDeleteInterceptor>();
        services.AddScoped<AuditingInterceptor>();

        services.AddDbContext<IdentityDbContext>((sp, options) => options
            .UseNpgsql(connectionString)
            .AddInterceptors(
                sp.GetRequiredService<TenantGuardInterceptor>(),
                sp.GetRequiredService<SoftDeleteInterceptor>(),
                sp.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork, IdentityUnitOfWork>();
        services.AddScoped<ITenantAdminLock, TenantAdminLock>();
        services.AddScoped<IUserSessionRevoker, PersistedGrantSessionRevoker>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddScoped<IdentitySeeder>();
        services.AddScoped<IPersistedGrantStore, PersistedGrantStore>();
        services.AddScoped<ExpiredGrantCleaner>();

        return services;
    }
}
