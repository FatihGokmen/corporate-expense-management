using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using BuildingBlocks.Domain;
using FluentValidation;
using Identity.Application.Abstractions;
using Identity.Application.Users;
using Identity.Domain;
using Identity.Domain.Users;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace Identity.Tests.Application;

public class UserServiceTests
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ITenantAdminLock> _adminLock = new();
    private readonly Mock<IUserSessionRevoker> _sessions = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly User _admin = User.Create("admin@demo.com", "Admin", "hash", [IdentityRoles.Admin]);

    public UserServiceTests()
    {
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns("hashed");
        _adminLock.Setup(l => l.AcquireAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Mock<ILockedTransaction>().Object);
        _currentUser.Setup(c => c.UserId).Returns(_admin.Id);
        _users.Setup(u => u.GetByIdAsync(_admin.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_admin);
        _users.Setup(u => u.CountActiveAdminsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(2);
    }

    private UserService Service() => new(
        _users.Object,
        _unitOfWork.Object,
        _adminLock.Object,
        _sessions.Object,
        _hasher.Object,
        _currentUser.Object,
        new FakeTimeProvider(),
        new CreateUserRequestValidator(),
        new UpdateUserRequestValidator(),
        new SetRolesRequestValidator(),
        new ResetPasswordRequestValidator(),
        new UserListQueryValidator());

    private User Existing(params string[] roles)
    {
        var user = User.Create($"{Guid.NewGuid():N}@demo.com", "Someone", "hash", roles);
        _users.Setup(u => u.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        return user;
    }

    [Fact]
    public async Task Create_rejects_taken_email_in_same_tenant()
    {
        _users.Setup(u => u.EmailExistsAsync("AYSE@DEMO.COM", null, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var ex = await Assert.ThrowsAsync<DomainException>(() => Service().CreateAsync(
            new CreateUserRequest("ayse@demo.com", "Ayşe", "Strong123", [IdentityRoles.Personnel]), CancellationToken.None));

        Assert.Equal(IdentityErrors.EmailTaken, ex.Code);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_hashes_password_and_never_returns_it()
    {
        User? added = null;
        _users.Setup(u => u.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, _) => added = u);

        var dto = await Service().CreateAsync(
            new CreateUserRequest("new@demo.com", "New User", "Strong123", [IdentityRoles.Hr]), CancellationToken.None);

        Assert.Equal("hashed", added!.PasswordHash);
        Assert.Equal(["HR"], dto.Roles);
        Assert.DoesNotContain(typeof(UserDto).GetProperties(), p => p.Name.Contains("Password", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Create_rejects_weak_password_as_validation_error()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Service().CreateAsync(
            new CreateUserRequest("new@demo.com", "New User", "weak", [IdentityRoles.Hr]), CancellationToken.None));
    }

    [Fact]
    public async Task Admin_cannot_remove_own_admin_role()
    {
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            Service().SetRolesAsync(_admin.Id, new SetRolesRequest([IdentityRoles.Hr]), CancellationToken.None));

        Assert.Equal(IdentityErrors.CannotRemoveOwnAdmin, ex.Code);
    }

    [Fact]
    public async Task Last_admin_cannot_lose_admin_role()
    {
        var other = Existing(IdentityRoles.Admin);
        _users.Setup(u => u.CountActiveAdminsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            Service().SetRolesAsync(other.Id, new SetRolesRequest([IdentityRoles.Personnel]), CancellationToken.None));

        Assert.Equal(IdentityErrors.LastAdmin, ex.Code);
    }

    [Fact]
    public async Task Last_admin_cannot_be_deleted()
    {
        var other = Existing(IdentityRoles.Admin);
        _users.Setup(u => u.CountActiveAdminsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var ex = await Assert.ThrowsAsync<DomainException>(() => Service().DeleteAsync(other.Id, CancellationToken.None));

        Assert.Equal(IdentityErrors.LastAdmin, ex.Code);
    }

    [Fact]
    public async Task Admin_cannot_delete_self()
    {
        var ex = await Assert.ThrowsAsync<DomainException>(() => Service().DeleteAsync(_admin.Id, CancellationToken.None));

        Assert.Equal(IdentityErrors.CannotDeleteSelf, ex.Code);
    }

    [Fact]
    public async Task Delete_removes_user_and_saves()
    {
        var other = Existing(IdentityRoles.Personnel);

        await Service().DeleteAsync(other.Id, CancellationToken.None);

        _users.Verify(u => u.Remove(other), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Unknown_user_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service().GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Caller_whose_admin_role_was_removed_is_forbidden_even_with_old_token()
    {
        _admin.SetRoles([IdentityRoles.Hr]);
        var other = Existing(IdentityRoles.Personnel);

        await Assert.ThrowsAsync<ForbiddenException>(() => Service().DeleteAsync(other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Unlock_clears_lockout()
    {
        var other = Existing(IdentityRoles.Personnel);
        var now = DateTime.UtcNow;
        for (var i = 0; i < User.MaxFailedLoginAttempts; i++)
        {
            other.RegisterFailedLogin(now);
        }

        await Service().UnlockAsync(other.Id, CancellationToken.None);

        Assert.False(other.IsLockedOut(now));
    }

    [Fact]
    public async Task Reset_password_ends_existing_sessions()
    {
        var user = Existing(IdentityRoles.Personnel);

        await Service().ResetPasswordAsync(user.Id, new ResetPasswordRequest("Changed456"), CancellationToken.None);

        _sessions.Verify(s => s.RevokeAllAsync(user.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Role_change_and_delete_end_existing_sessions()
    {
        var promoted = Existing(IdentityRoles.Personnel);
        var removed = Existing(IdentityRoles.Personnel);

        await Service().SetRolesAsync(promoted.Id, new SetRolesRequest([IdentityRoles.Hr]), CancellationToken.None);
        await Service().DeleteAsync(removed.Id, CancellationToken.None);

        _sessions.Verify(s => s.RevokeAllAsync(promoted.Id, It.IsAny<CancellationToken>()), Times.Once);
        _sessions.Verify(s => s.RevokeAllAsync(removed.Id, It.IsAny<CancellationToken>()), Times.Once);
    }
}
