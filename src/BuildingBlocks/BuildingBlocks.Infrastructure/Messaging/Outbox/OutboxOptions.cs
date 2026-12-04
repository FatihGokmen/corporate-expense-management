namespace BuildingBlocks.Infrastructure.Messaging.Outbox;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    public int BatchSize { get; set; } = 50;

    /// <summary>After this many failed attempts a message is left for manual inspection.</summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>
    /// How long a claimed batch is reserved for one dispatcher. If the process dies while publishing,
    /// another instance takes the messages over once this expires.
    /// </summary>
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromSeconds(30);
}
