using BuildingBlocks.Infrastructure.Messaging.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Notification.Infrastructure.Persistence;

/// <summary>
/// Notifications are only logged, so the service stores nothing but the ids of handled messages.
/// </summary>
public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplyInbox();
}
