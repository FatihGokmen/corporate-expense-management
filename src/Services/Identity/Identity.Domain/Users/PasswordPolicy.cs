using BuildingBlocks.Domain;

namespace Identity.Domain.Users;

public static class PasswordPolicy
{
    public const int MinLength = 8;

    public static void Validate(string password)
    {
        if (string.IsNullOrEmpty(password)
            || password.Length < MinLength
            || !password.Any(char.IsUpper)
            || !password.Any(char.IsLower)
            || !password.Any(char.IsDigit))
        {
            throw new DomainException(
                IdentityErrors.WeakPassword,
                $"Password must be at least {MinLength} characters and contain an upper case letter, a lower case letter and a digit.");
        }
    }
}
