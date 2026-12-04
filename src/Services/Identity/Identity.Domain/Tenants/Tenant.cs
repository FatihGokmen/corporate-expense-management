using BuildingBlocks.Domain;

namespace Identity.Domain.Tenants;

/// <summary>
/// A customer company. Tenants are not tenant-scoped themselves; users log in with the tenant code.
/// </summary>
public sealed class Tenant : AuditableEntity
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;

    private Tenant()
    {
        Name = string.Empty;
        Code = string.Empty;
    }

    private Tenant(Guid id, string name, string code)
    {
        Id = id;
        Name = name;
        Code = code;
        IsActive = true;
    }

    public string Name { get; private set; }

    public string Code { get; private set; }

    public bool IsActive { get; private set; }

    public static Tenant Create(string name, string code) => Create(Guid.CreateVersion7(), name, code);

    public static Tenant Create(Guid id, string name, string code)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            throw new DomainException(IdentityErrors.InvalidName, "Tenant name is required.");
        }

        return new Tenant(id, name.Trim(), NormalizeCode(code));
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    public static string NormalizeCode(string code)
    {
        var normalized = code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Length == 0 || normalized.Length > CodeMaxLength || !normalized.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw new DomainException(IdentityErrors.InvalidTenantCode, "Tenant code may contain only letters, digits and dashes.");
        }

        return normalized;
    }
}
