using Microsoft.EntityFrameworkCore;

namespace BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>
/// A message this service has started or finished handling. The primary key makes consumers idempotent;
/// <see cref="LockedUntil"/> marks a message that is being handled right now.
/// </summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; init; }

    public required string Type { get; init; }

    public DateTime ReceivedAt { get; init; }

    public DateTime? ProcessedAt { get; init; }

    public DateTime? LockedUntil { get; init; }
}

public static class InboxModelBuilderExtensions
{
    public static ModelBuilder ApplyInbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InboxMessage>(b =>
        {
            // Explicit column names: the inbox store claims rows with raw SQL.
            b.ToTable("inbox_messages");
            b.HasKey(m => m.MessageId);
            b.Property(m => m.MessageId).HasColumnName("message_id").ValueGeneratedNever();
            b.Property(m => m.Type).HasColumnName("type").HasMaxLength(200);
            b.Property(m => m.ReceivedAt).HasColumnName("received_at");
            b.Property(m => m.ProcessedAt).HasColumnName("processed_at");
            b.Property(m => m.LockedUntil).HasColumnName("locked_until");
            b.HasIndex(m => m.ProcessedAt);
        });

        return modelBuilder;
    }
}
