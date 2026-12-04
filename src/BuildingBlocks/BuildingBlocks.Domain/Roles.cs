namespace BuildingBlocks.Domain;

/// <summary>Static roles shared by every tenant and every service; the single definition of the role names.</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Hr = "HR";
    public const string Personnel = "Personnel";

    public static IReadOnlyList<string> All { get; } = [Admin, Hr, Personnel];

    public static bool IsDefined(string role) => All.Contains(role, StringComparer.Ordinal);
}
