using BuildingBlocks.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Base context for every service database. Applies the tenant and soft-delete query filters
/// to all entities that opt in through <see cref="Domain.ITenantScoped"/> and <see cref="Domain.ISoftDeletable"/>.
/// </summary>
public abstract class AppDbContext(DbContextOptions options, ITenantContext tenantContext) : DbContext(options)
{
    public const string TenantFilter = "Tenant";
    public const string SoftDeleteFilter = "SoftDelete";

    /// <summary>Read by the tenant query filter on every query; null means "no tenant", which matches nothing.</summary>
    public Guid? CurrentTenantId => tenantContext.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyTenantAndSoftDeleteFilters(this);
    }
}
