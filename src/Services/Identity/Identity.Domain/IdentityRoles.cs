namespace Identity.Domain;

/// <summary>
/// Static roles shared by every tenant. Kept in the domain because role validity is a domain rule.
/// </summary>
public static class IdentityRoles
{
    public const string Admin = "Admin";
    public const string Hr = "HR";
    public const string Personnel = "Personnel";

    public static IReadOnlyList<string> All { get; } = [Admin, Hr, Personnel];

    public static bool IsDefined(string role) => All.Contains(role, StringComparer.Ordinal);
}
