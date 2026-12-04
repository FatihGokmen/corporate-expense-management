using Microsoft.EntityFrameworkCore;

namespace BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>Id of a message that has been handled. The primary key is what makes consumers idempotent.</summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; init; }

    public required string Type { get; init; }

    public DateTime ProcessedAt { get; init; }
}

public static class InboxModelBuilderExtensions
{
    public static ModelBuilder ApplyInbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InboxMessage>(b =>
        {
            b.ToTable("inbox_messages");
            b.HasKey(m => m.MessageId);
            b.Property(m => m.MessageId).HasColumnName("message_id").ValueGeneratedNever();
            b.Property(m => m.Type).HasColumnName("type").HasMaxLength(200);
            b.Property(m => m.ProcessedAt).HasColumnName("processed_at");
        });

        return modelBuilder;
    }
}
