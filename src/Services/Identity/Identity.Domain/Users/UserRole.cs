namespace Identity.Domain.Users;

public sealed class UserRole
{
    private UserRole()
    {
        Role = string.Empty;
    }

    internal UserRole(Guid userId, string role)
    {
        UserId = userId;
        Role = role;
    }

    public Guid UserId { get; private set; }

    public string Role { get; private set; }
}
