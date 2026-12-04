using Identity.Domain.Users;
using Microsoft.AspNetCore.Identity;
using IPasswordHasher = Identity.Application.Abstractions.IPasswordHasher;

namespace Identity.Infrastructure.Security;

/// <summary>PBKDF2 hashing from ASP.NET Core Identity; the hash format carries its own salt and iteration count.</summary>
internal sealed class AspNetPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string passwordHash, string password) =>
        _hasher.VerifyHashedPassword(null!, passwordHash, password) is not PasswordVerificationResult.Failed;
}
