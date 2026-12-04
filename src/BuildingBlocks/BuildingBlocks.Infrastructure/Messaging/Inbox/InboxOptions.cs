namespace BuildingBlocks.Infrastructure.Messaging.Inbox;

public sealed class InboxOptions
{
    public const string SectionName = "Inbox";

    /// <summary>
    /// How long a claim protects a message from parallel handling. A claim left by a crashed process
    /// expires after this and the redelivered message is handled again.
    /// </summary>
    public TimeSpan ClaimDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Handled message ids are kept this long to recognise late duplicates, then deleted.</summary>
    public int RetentionDays { get; set; } = 7;

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromHours(1);
}
