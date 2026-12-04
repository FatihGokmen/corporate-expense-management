using BuildingBlocks.Domain;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using Identity.Application.Abstractions;
using Identity.Application.Authentication;
using Identity.Domain;
using Identity.Domain.Tenants;
using Identity.Domain.Users;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace Identity.Tests.Application;

public class CredentialServiceTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
    private readonly Mock<ITenantRepository> _tenants = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Tenant _tenant = Tenant.Create("Acme", "acme");
    private readonly User _user = User.Create("hr@demo.com", "Hr User", "real-hash", [Roles.Hr]);

    public CredentialServiceTests()
    {
        _tenants.Setup(t => t.GetByCodeAsync("acme", It.IsAny<CancellationToken>())).ReturnsAsync(_tenant);
        _users.Setup(u => u.GetByEmailAsync("HR@DEMO.COM", It.IsAny<CancellationToken>())).ReturnsAsync(_user);
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns("dummy-hash");
    }

    private CredentialService Service() => new(
        _tenants.Object, _users.Object, new Mock<ITenantContextSetter>().Object, _hasher.Object, _unitOfWork.Object, _clock);

    [Fact]
    public async Task Locked_out_user_still_costs_a_password_check()
    {
        for (var i = 0; i < User.MaxFailedLoginAttempts; i++)
        {
            _user.RegisterFailedLogin(_clock.GetUtcNow().UtcDateTime);
        }

        var result = await Service().ValidateAsync("acme", "hr@demo.com", "Demo123!", CancellationToken.None);

        Assert.Null(result);
        _hasher.Verify(h => h.Verify(It.IsAny<string>(), "Demo123!"), Times.Once);
    }

    [Fact]
    public async Task Failed_login_is_retried_on_a_fresh_copy_after_a_concurrency_conflict()
    {
        _hasher.Setup(h => h.Verify("real-hash", "Wrong123!")).Returns(false);
        _unitOfWork.SetupSequence(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException())
            .ReturnsAsync(1);

        var result = await Service().ValidateAsync("acme", "hr@demo.com", "Wrong123!", CancellationToken.None);

        Assert.Null(result);
        _users.Verify(u => u.ReloadAsync(_user, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}
