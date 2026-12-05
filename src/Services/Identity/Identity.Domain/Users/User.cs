using System.Diagnostics.CodeAnalysis;
using BuildingBlocks.Domain;

namespace Identity.Domain.Users;

public sealed class User : TenantEntity
{
    public const int EmailMaxLength = 256;
    public const int FullNameMaxLength = 200;
    public const int MaxFailedLoginAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly List<UserRole> _roles = [];

    private User()
    {
        Email = string.Empty;
        NormalizedEmail = string.Empty;
        FullName = string.Empty;
        PasswordHash = string.Empty;
    }

    private User(Guid id, string email, string fullName, string passwordHash)
    {
        Id = id;
        SetEmail(email);
        FullName = NormalizeFullName(fullName);
        PasswordHash = passwordHash;
    }

    public string Email { get; private set; }

    public string NormalizedEmail { get; private set; }

    public string FullName { get; private set; }

    public string PasswordHash { get; private set; }

    public int AccessFailedCount { get; private set; }

    public DateTime? LockoutEndUtc { get; private set; }

    /// <summary>All role records held in memory, including the ones removed during this change.</summary>
    public IReadOnlyCollection<UserRole> Roles => _roles.AsReadOnly();

    public IReadOnlyList<string> RoleNames => [.. ActiveRoles.Select(r => r.Role).Order(StringComparer.Ordinal)];

    private IEnumerable<UserRole> ActiveRoles => _roles.Where(r => !r.IsDeleted);

    public static User Create(string email, string fullName, string passwordHash, IEnumerable<string> roles) =>
        Create(Guid.CreateVersion7(), email, fullName, passwordHash, roles);

    public static User Create(Guid id, string email, string fullName, string passwordHash, IEnumerable<string> roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        var user = new User(id, email, fullName, passwordHash);
        user.SetRoles(roles);
        return user;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    public void UpdateProfile(string email, string fullName)
    {
        SetEmail(email);
        FullName = NormalizeFullName(fullName);
    }

    public void SetRoles(IEnumerable<string> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);

        var requested = roles.Distinct(StringComparer.Ordinal).ToList();
        if (requested.Count == 0)
        {
            throw new DomainException(IdentityErrors.RoleRequired, "A user must have at least one role.");
        }

        foreach (var role in requested)
        {
            EnsureDefined(role);
        }

        foreach (var role in ActiveRoles.Where(r => !requested.Contains(r.Role, StringComparer.Ordinal)))
        {
            role.Revoke();
        }

        foreach (var role in requested)
        {
            Grant(role);
        }
    }

    public void AssignRole(string role)
    {
        EnsureDefined(role);
        Grant(role);
    }

    public void RemoveRole(string role)
    {
        var active = ActiveRoles.ToList();
        if (active.Count == 1 && HasRole(role))
        {
            throw new DomainException(IdentityErrors.RoleRequired, "A user must have at least one role.");
        }

        foreach (var removed in active.Where(r => r.Role == role))
        {
            removed.Revoke();
        }
    }

    public bool HasRole(string role) => ActiveRoles.Any(r => r.Role == role);

    protected override void OnTenantAssigned(Guid tenantId)
    {
        foreach (var role in _roles)
        {
            role.AssignTenant(tenantId);
        }
    }

    /// <summary>A role removed earlier in the same change is restored instead of being added twice.</summary>
    private void Grant(string role)
    {
        if (HasRole(role))
        {
            return;
        }

        var removed = _roles.Find(r => r.Role == role && r.IsDeleted);
        if (removed is not null)
        {
            removed.Grant();
            return;
        }

        _roles.Add(new UserRole(Id, TenantId, role));
    }

    public void ChangePassword(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
    }

    public bool IsLockedOut(DateTime nowUtc) => LockoutEndUtc is { } end && end > nowUtc;

    public void RegisterFailedLogin(DateTime nowUtc)
    {
        AccessFailedCount++;
        if (AccessFailedCount >= MaxFailedLoginAttempts)
        {
            LockoutEndUtc = nowUtc + LockoutDuration;
            AccessFailedCount = 0;
        }
    }

    public void RegisterSuccessfulLogin() => Unlock();

    public void Unlock()
    {
        AccessFailedCount = 0;
        LockoutEndUtc = null;
    }

    [MemberNotNull(nameof(Email), nameof(NormalizedEmail))]
    private void SetEmail(string email)
    {
        var trimmed = email?.Trim() ?? string.Empty;
        var at = trimmed.IndexOf('@', StringComparison.Ordinal);
        if (trimmed.Length > EmailMaxLength || at <= 0 || at == trimmed.Length - 1 || trimmed.Contains(' ', StringComparison.Ordinal))
        {
            throw new DomainException(IdentityErrors.InvalidEmail, "Email address is not valid.");
        }

        Email = trimmed;
        NormalizedEmail = NormalizeEmail(trimmed);
    }

    private static string NormalizeFullName(string fullName)
    {
        var trimmed = fullName?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > FullNameMaxLength)
        {
            throw new DomainException(IdentityErrors.InvalidName, "Full name is required.");
        }

        return trimmed;
    }

    private static void EnsureDefined(string role)
    {
        if (!BuildingBlocks.Domain.Roles.IsDefined(role))
        {
            throw new DomainException(IdentityErrors.InvalidRole, $"Unknown role '{role}'.");
        }
    }
}
