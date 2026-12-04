namespace Notification.Domain;

/// <summary>Who receives a notification: a specific user, or everyone in a role of the tenant.</summary>
public sealed record Recipient
{
    private Recipient(Guid? userId, string? role)
    {
        UserId = userId;
        Role = role;
    }

    public Guid? UserId { get; }

    public string? Role { get; }

    public static Recipient User(Guid userId) =>
        userId == Guid.Empty ? throw new ArgumentException("User id is required.", nameof(userId)) : new(userId, null);

    public static Recipient InRole(string role) =>
        string.IsNullOrWhiteSpace(role) ? throw new ArgumentException("Role is required.", nameof(role)) : new(null, role);

    public override string ToString() => UserId is { } id ? $"user {id}" : $"role {Role}";
}

public enum NotificationKind
{
    ApprovalRequested,
    ExpenseApproved,
    ExpenseRejected,
}

public sealed record NotificationMessage(
    Guid TenantId,
    NotificationKind Kind,
    Recipient Recipient,
    string Subject,
    string Body,
    Guid ExpenseId);
