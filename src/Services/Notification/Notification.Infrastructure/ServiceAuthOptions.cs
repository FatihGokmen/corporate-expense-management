namespace Notification.Infrastructure;

/// <summary>Client credentials used to call other services.</summary>
public sealed class ServiceAuthOptions
{
    public const string SectionName = "ServiceAuth";

    public Uri? TokenEndpoint { get; set; }

    public string ClientId { get; set; } = "notification-service";

    public string ClientSecret { get; set; } = string.Empty;

    public string Scope { get; set; } = "expense.internal";
}
