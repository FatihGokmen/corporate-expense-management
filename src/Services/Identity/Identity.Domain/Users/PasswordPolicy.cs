using BuildingBlocks.Domain;

namespace Identity.Domain.Users;

public static class PasswordPolicy
{
    public const int MinLength = 8;

    public const string Description =
        "Password must be at least 8 characters and contain an upper case letter, a lower case letter and a digit.";

    public static bool IsSatisfiedBy(string? password) =>
        !string.IsNullOrEmpty(password)
        && password.Length >= MinLength
        && password.Any(char.IsUpper)
        && password.Any(char.IsLower)
        && password.Any(char.IsDigit);

    public static void Validate(string password)
    {
        if (!IsSatisfiedBy(password))
        {
            throw new DomainException(IdentityErrors.WeakPassword, Description);
        }
    }
}
