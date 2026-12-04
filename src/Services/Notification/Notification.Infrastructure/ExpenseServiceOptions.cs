namespace Notification.Infrastructure;

public sealed class ExpenseServiceOptions
{
    public const string SectionName = "ExpenseService";

    public Uri? BaseUrl { get; set; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
