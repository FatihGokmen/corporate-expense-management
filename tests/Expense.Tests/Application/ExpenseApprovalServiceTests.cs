namespace Expense.Tests.Application;

using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using Expense.Application.Abstractions;
using Expense.Application.Expenses;
using Expense.Application.Expenses.Validators;
using Expense.Domain.Expenses;
using FluentValidation;
using Moq;

public class ExpenseApprovalServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private readonly Mock<IExpenseRepository> _repository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUser> _user = new();
    private readonly Mock<TimeProvider> _clock = new();
    private readonly Guid _hrUserId = Guid.NewGuid();

    public ExpenseApprovalServiceTests()
    {
        _clock.Setup(c => c.GetUtcNow()).Returns(Now);
        _user.Setup(u => u.UserId).Returns(_hrUserId);
        _user.Setup(u => u.Name).Returns("Hande HR");
        var roles = new HashSet<string> { "HR" };
        _user.Setup(u => u.Roles).Returns(roles);
        _user.Setup(u => u.IsInRole(It.IsAny<string>())).Returns<string>(roles.Contains);
    }

    private ExpenseApprovalService CreateService() => new(
        _repository.Object,
        _unitOfWork.Object,
        _user.Object,
        _clock.Object,
        new RejectExpenseRequestValidator());

    private Expense StoredPending(decimal amountTry)
    {
        var requester = Guid.NewGuid();
        var expense = Expense.Create(requester, "Ayse Yilmaz", ExpenseCategory.Supplies, new Money(amountTry, Currency.TRY), "Office supplies for the new team");
        expense.Submit(requester, 1m, Now.UtcDateTime);
        _repository.Setup(r => r.GetWithHistoryAsync(expense.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expense);
        return expense;
    }

    [Fact]
    public async Task Approve_passes_current_user_as_approver()
    {
        var expense = StoredPending(1200m);

        var result = await CreateService().ApproveAsync(expense.Id, CancellationToken.None);

        Assert.Equal(ExpenseStatus.Approved, result.Status);
        var entry = Assert.Single(result.History);
        Assert.Equal(_hrUserId, entry.ActorId);
        Assert.Equal("Hande HR", entry.ActorName);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reject_stores_reason_given_by_current_user()
    {
        var expense = StoredPending(1200m);

        var result = await CreateService().RejectAsync(
            expense.Id,
            new RejectExpenseRequest("Receipt is missing for this purchase"),
            CancellationToken.None);

        Assert.Equal(ExpenseStatus.Rejected, result.Status);
        Assert.Equal("Receipt is missing for this purchase", result.RejectionReason);
        Assert.Equal(_hrUserId, Assert.Single(result.History).ActorId);
    }

    [Fact]
    public async Task Concurrent_decision_conflict_is_reported_not_swallowed()
    {
        var expense = StoredPending(1200m);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException());

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => CreateService().ApproveAsync(expense.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Approve_without_name_claim_is_forbidden()
    {
        var expense = StoredPending(1200m);
        _user.Setup(u => u.Name).Returns((string?)null);

        await Assert.ThrowsAsync<ForbiddenException>(() => CreateService().ApproveAsync(expense.Id, CancellationToken.None));

        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reject_with_short_reason_fails_validation_before_loading()
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            CreateService().RejectAsync(Guid.NewGuid(), new RejectExpenseRequest("too short"), CancellationToken.None));

        _repository.Verify(r => r.GetWithHistoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
