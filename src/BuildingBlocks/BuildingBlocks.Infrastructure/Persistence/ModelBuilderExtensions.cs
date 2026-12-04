using System.Linq.Expressions;
using BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace BuildingBlocks.Infrastructure.Persistence;

public static class ModelBuilderExtensions
{
    /// <summary>
    /// Registers the named query filters once for all entity types, so no repository or query can forget them.
    /// </summary>
    public static ModelBuilder ApplyTenantAndSoftDeleteFilters(this ModelBuilder modelBuilder, AppDbContext context)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;
            if (entityType.IsOwned() || entityType.BaseType is not null)
            {
                continue;
            }

            if (typeof(ITenantScoped).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasQueryFilter(AppDbContext.TenantFilter, TenantFilter(clrType, context));
                modelBuilder.Entity(clrType).HasIndex(nameof(ITenantScoped.TenantId));
            }

            if (typeof(ISoftDeletable).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasQueryFilter(AppDbContext.SoftDeleteFilter, SoftDeleteFilter(clrType));
            }
        }

        return modelBuilder;
    }

    // e => (Guid?)e.TenantId == context.CurrentTenantId
    // Referencing the context instance makes EF evaluate CurrentTenantId per query instead of caching a value.
    private static LambdaExpression TenantFilter(Type clrType, AppDbContext context)
    {
        var entity = Expression.Parameter(clrType, "e");
        var tenantId = Expression.Convert(
            Expression.Property(entity, nameof(ITenantScoped.TenantId)),
            typeof(Guid?));
        var current = Expression.Property(Expression.Constant(context), nameof(AppDbContext.CurrentTenantId));

        return Expression.Lambda(Expression.Equal(tenantId, current), entity);
    }

    // e => !e.IsDeleted
    private static LambdaExpression SoftDeleteFilter(Type clrType)
    {
        var entity = Expression.Parameter(clrType, "e");
        var isDeleted = Expression.Property(entity, nameof(ISoftDeletable.IsDeleted));

        return Expression.Lambda(Expression.Not(isDeleted), entity);
    }
}
