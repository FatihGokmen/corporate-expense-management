using BuildingBlocks.Domain;
using Identity.Domain;
using Identity.Domain.Users;

namespace Identity.Tests.Domain;

public class UserTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

    private static User NewUser(params string[] roles) =>
        User.Create("ayse@demo.com", "Ayşe Yılmaz", "hash", roles.Length == 0 ? [IdentityRoles.Personnel] : roles);

    [Fact]
    public void Fifth_failed_login_locks_user_for_15_minutes()
    {
        var user = NewUser();

        for (var i = 0; i < 4; i++)
        {
            user.RegisterFailedLogin(Now);
        }

        Assert.False(user.IsLockedOut(Now));

        user.RegisterFailedLogin(Now);

        Assert.True(user.IsLockedOut(Now));
        Assert.True(user.IsLockedOut(Now.AddMinutes(14)));
        Assert.False(user.IsLockedOut(Now.AddMinutes(15)));
        Assert.Equal(0, user.AccessFailedCount);
    }

    [Fact]
    public void Successful_login_resets_failed_attempts()
    {
        var user = NewUser();
        user.RegisterFailedLogin(Now);
        user.RegisterFailedLogin(Now);

        user.RegisterSuccessfulLogin();

        Assert.Equal(0, user.AccessFailedCount);
        Assert.Null(user.LockoutEndUtc);
    }

    [Fact]
    public void Unknown_role_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => NewUser("Manager"));

        Assert.Equal(IdentityErrors.InvalidRole, ex.Code);
    }

    [Fact]
    public void User_without_roles_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() =>
            User.Create("ayse@demo.com", "Ayşe Yılmaz", "hash", []));

        Assert.Equal(IdentityErrors.RoleRequired, ex.Code);
    }

    [Fact]
    public void User_can_have_multiple_roles()
    {
        var user = NewUser(IdentityRoles.Hr, IdentityRoles.Admin);

        Assert.Equal([IdentityRoles.Admin, IdentityRoles.Hr], user.RoleNames);
    }

    [Fact]
    public void Removing_the_last_role_is_rejected()
    {
        var user = NewUser(IdentityRoles.Hr);

        var ex = Assert.Throws<DomainException>(() => user.RemoveRole(IdentityRoles.Hr));

        Assert.Equal(IdentityErrors.RoleRequired, ex.Code);
    }

    [Fact]
    public void Email_is_normalized_for_uniqueness_checks()
    {
        var user = User.Create("  Ayse@Demo.com ", "Ayşe Yılmaz", "hash", [IdentityRoles.Personnel]);

        Assert.Equal("Ayse@Demo.com", user.Email);
        Assert.Equal("AYSE@DEMO.COM", user.NormalizedEmail);
    }

    [Fact]
    public void Invalid_email_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() =>
            User.Create("not-an-email", "Ayşe Yılmaz", "hash", [IdentityRoles.Personnel]));

        Assert.Equal(IdentityErrors.InvalidEmail, ex.Code);
    }

    [Theory]
    [InlineData("short1A")]
    [InlineData("alllowercase1")]
    [InlineData("ALLUPPERCASE1")]
    [InlineData("NoDigitsHere")]
    [InlineData("")]
    public void Weak_password_is_rejected(string password)
    {
        var ex = Assert.Throws<DomainException>(() => PasswordPolicy.Validate(password));

        Assert.Equal(IdentityErrors.WeakPassword, ex.Code);
    }

    [Fact]
    public void Strong_password_is_accepted()
    {
        PasswordPolicy.Validate("Demo123!");
    }

    [Fact]
    public void Tenant_code_is_normalized_to_lower_case()
    {
        var tenant = Identity.Domain.Tenants.Tenant.Create("Acme Teknoloji", " ACME ");

        Assert.Equal("acme", tenant.Code);
        Assert.True(tenant.IsActive);
    }
}
