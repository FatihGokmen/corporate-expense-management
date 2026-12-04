namespace Identity.Application.Users;

/// <summary>User as returned by the API. Deliberately has no password related fields.</summary>
public sealed record UserDto(
    Guid Id,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    bool IsLockedOut,
    DateTime CreatedAt);

public sealed record CreateUserRequest(string Email, string FullName, string Password, IReadOnlyList<string> Roles);

public sealed record UpdateUserRequest(string Email, string FullName);

public sealed record SetRolesRequest(IReadOnlyList<string> Roles);

public sealed record ResetPasswordRequest(string NewPassword);
