using BuildingBlocks.Application.Abstractions;
using Identity.Application.Abstractions;
using Identity.Domain;
using Identity.Domain.Tenants;
using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Seed;

/// <summary>
/// Demo tenants and users. Both tenants deliberately use the same email addresses to show
/// that email uniqueness is scoped to a tenant. Safe to run on every start.
/// </summary>
public sealed class IdentitySeeder(IdentityDbContext db, ITenantContextSetter tenantContext, IPasswordHasher passwordHasher)
{
    public const string DemoPassword = "Demo123!";

    private sealed record SeedUser(Guid Id, string Email, string FullName, string[] Roles);

    private sealed record SeedTenant(Guid Id, string Name, string Code, SeedUser[] Users);

    private static readonly SeedTenant[] Tenants =
    [
        new(SeedIds.AcmeTenant, "Acme Teknoloji", "acme",
        [
            new(SeedIds.AcmeAdmin, "admin@demo.com", "Selin Kaya", [IdentityRoles.Admin]),
            new(SeedIds.AcmeHr, "hr@demo.com", "Burak Demir", [IdentityRoles.Hr]),
            new(SeedIds.AcmeAyse, "ayse@demo.com", "Ayşe Yılmaz", [IdentityRoles.Personnel]),
            new(SeedIds.AcmeMehmet, "mehmet@demo.com", "Mehmet Çelik", [IdentityRoles.Personnel]),
            new(SeedIds.AcmeManager, "yonetici@demo.com", "Zeynep Aydın", [IdentityRoles.Hr, IdentityRoles.Admin]),
        ]),
        new(SeedIds.GlobexTenant, "Globex Lojistik", "globex",
        [
            new(SeedIds.GlobexAdmin, "admin@demo.com", "Emre Şahin", [IdentityRoles.Admin]),
            new(SeedIds.GlobexHr, "hr@demo.com", "Elif Koç", [IdentityRoles.Hr]),
            new(SeedIds.GlobexAyse, "ayse@demo.com", "Ayşe Arslan", [IdentityRoles.Personnel]),
            new(SeedIds.GlobexMehmet, "mehmet@demo.com", "Mehmet Öztürk", [IdentityRoles.Personnel]),
            new(SeedIds.GlobexManager, "yonetici@demo.com", "Can Yıldız", [IdentityRoles.Hr, IdentityRoles.Admin]),
        ]),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        foreach (var seed in Tenants)
        {
            if (!await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == seed.Id, cancellationToken))
            {
                db.Tenants.Add(Tenant.Create(seed.Id, seed.Name, seed.Code));
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var seed in Tenants)
        {
            tenantContext.SetTenant(seed.Id);

            foreach (var seedUser in seed.Users)
            {
                if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == seedUser.Id, cancellationToken))
                {
                    continue;
                }

                var user = User.Create(seedUser.Id, seedUser.Email, seedUser.FullName, passwordHasher.Hash(DemoPassword), seedUser.Roles);
                user.AssignTenant(seed.Id);
                db.Users.Add(user);
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
