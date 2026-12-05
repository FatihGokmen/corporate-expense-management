using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BuildingBlocks.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Turns every delete of a soft-deletable entity into an update of its deletion flags. Rows are never removed.
/// <list type="bullet">
/// <item>Children that EF deleted together with the parent (owned collections, cascade deletes) are kept:
/// soft-deletable children are soft deleted as well, other children are left untouched.</item>
/// <item>Update fields are stamped here too, so the result does not depend on the order of the interceptors.</item>
/// <item>Children that the aggregate marked as removed get the deletion time and user here.</item>
/// </list>
/// </summary>
public sealed class SoftDeleteInterceptor(ICurrentUser currentUser, TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ConvertDeletes(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ConvertDeletes(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ConvertDeletes(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var deleted = context.ChangeTracker.Entries()
            .Where(e => e.State == EntityState.Deleted && e.Entity is ISoftDeletable)
            .ToList();

        foreach (var entry in deleted)
        {
            SoftDelete(entry, now);
        }

        var removedByDomain = context.ChangeTracker.Entries<ISoftDeletable>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified && e.Entity is { IsDeleted: true, DeletedAt: null })
            .ToList();

        foreach (var entry in removedByDomain)
        {
            entry.Entity.MarkDeleted(currentUser.UserId, now);
        }
    }

    private void SoftDelete(EntityEntry entry, DateTime now)
    {
        entry.State = EntityState.Modified;
        ((ISoftDeletable)entry.Entity).MarkDeleted(currentUser.UserId, now);
        if (entry.Entity is IAuditable auditable)
        {
            auditable.SetUpdated(currentUser.UserId, now);
        }

        KeepChildren(entry, now);
    }

    private void KeepChildren(EntityEntry parent, DateTime now)
    {
        var children = parent.Navigations
            .Where(n => n.Metadata is INavigation { IsOnDependent: false })
            .SelectMany(TrackedTargets)
            .Where(child => child.State == EntityState.Deleted)
            .ToList();

        foreach (var child in children)
        {
            if (child.Entity is ISoftDeletable)
            {
                SoftDelete(child, now);
            }
            else
            {
                // Owned value objects and plain children keep their rows as they are.
                child.State = EntityState.Unchanged;
                KeepChildren(child, now);
            }
        }
    }

    private static IEnumerable<EntityEntry> TrackedTargets(NavigationEntry navigation) => navigation switch
    {
        ReferenceEntry { TargetEntry: { } target } => [target],
        CollectionEntry { CurrentValue: { } items } collection =>
            items.Cast<object>().Select(item => collection.FindEntry(item)).OfType<EntityEntry>(),
        _ => [],
    };
}
