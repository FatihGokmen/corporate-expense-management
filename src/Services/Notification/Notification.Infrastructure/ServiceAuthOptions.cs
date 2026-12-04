namespace Notification.Infrastructure;

/// <summary>Client credentials used to call other services.</summary>
public sealed class ServiceAuthOptions
{
    public const string SectionName = "ServiceAuth";

    public Uri TokenEndpoint { get; set; } = null!;

    public string ClientId { get; set; } = "notification-service";

    public string ClientSecret { get; set; } = string.Empty;

    public string Scope { get; set; } = "expense.internal";
}

public sealed class ExpenseServiceOptions
{
    public const string SectionName = "ExpenseService";

    public Uri BaseUrl { get; set; } = null!;

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
