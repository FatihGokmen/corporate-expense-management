using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;

namespace Identity.Api.Hosting;

public static class DatabaseInitializer
{
    /// <summary>
    /// Applies migrations when <c>Database:MigrateOnStartup</c> is enabled and adds the demo tenants and users
    /// only when <c>Database:Seed</c> is enabled as well. Both are off unless the environment turns them on
    /// (Development settings, docker compose), so known demo passwords never reach other environments.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.MigrateAsync();

        if (app.Configuration.GetValue<bool>("Database:Seed"))
        {
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(CancellationToken.None);
        }
    }
}
