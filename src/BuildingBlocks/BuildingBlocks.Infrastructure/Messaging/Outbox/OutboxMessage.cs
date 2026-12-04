using Microsoft.EntityFrameworkCore;

namespace BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// An integration message waiting to be published. Written in the same transaction as the business change.
/// Technical record: not tenant filtered and not soft deleted.
/// </summary>
public sealed class OutboxMessage
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required string Exchange { get; init; }

    public required string RoutingKey { get; init; }

    public required string Type { get; init; }

    public required string Payload { get; init; }

    public Guid TenantId { get; init; }

    public string? CorrelationId { get; init; }

    public DateTime OccurredAt { get; init; }

    public DateTime? ProcessedAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    /// <summary>Dispatcher run that has claimed the row; together with <see cref="LockedUntil"/> it replaces a long row lock.</summary>
    public Guid? LockId { get; set; }

    public DateTime? LockedUntil { get; set; }
}

public static class OutboxModelBuilderExtensions
{
    public static ModelBuilder ApplyOutbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            // Explicit column names: the dispatcher locks rows with raw SQL.
            b.ToTable("outbox_messages");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id).HasColumnName("id");
            b.Property(m => m.Exchange).HasColumnName("exchange").HasMaxLength(200);
            b.Property(m => m.RoutingKey).HasColumnName("routing_key").HasMaxLength(200);
            b.Property(m => m.Type).HasColumnName("type").HasMaxLength(200);
            b.Property(m => m.Payload).HasColumnName("payload");
            b.Property(m => m.TenantId).HasColumnName("tenant_id");
            b.Property(m => m.CorrelationId).HasColumnName("correlation_id").HasMaxLength(64);
            b.Property(m => m.OccurredAt).HasColumnName("occurred_at");
            b.Property(m => m.ProcessedAt).HasColumnName("processed_at");
            b.Property(m => m.Attempts).HasColumnName("attempts");
            b.Property(m => m.LastError).HasColumnName("last_error").HasMaxLength(2000);
            b.Property(m => m.LockId).HasColumnName("lock_id");
            b.Property(m => m.LockedUntil).HasColumnName("locked_until");
            b.HasIndex(m => m.OccurredAt).HasFilter("processed_at IS NULL");
        });

        return modelBuilder;
    }
}
