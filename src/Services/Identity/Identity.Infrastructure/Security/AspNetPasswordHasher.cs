using Microsoft.AspNetCore.Identity;
using IPasswordHasher = Identity.Application.Abstractions.IPasswordHasher;

namespace Identity.Infrastructure.Security;

/// <summary>
/// PBKDF2 hashing from ASP.NET Core Identity; the hash format carries its own salt and iteration count.
/// The framework hasher does not use its user argument, so this instance is passed as the owner.
/// </summary>
internal sealed class AspNetPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<AspNetPasswordHasher> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(this, password);

    public bool Verify(string passwordHash, string password) =>
        _hasher.VerifyHashedPassword(this, passwordHash, password) is not PasswordVerificationResult.Failed;
}
