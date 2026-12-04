using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;

namespace Identity.Api.Hosting;

public static class DatabaseInitializer
{
    /// <summary>Applies migrations and demo data when <c>Database:MigrateOnStartup</c> is enabled (docker-compose).</summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.MigrateAsync();

        if (app.Configuration.GetValue("Database:Seed", true))
        {
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(CancellationToken.None);
        }
    }
}
