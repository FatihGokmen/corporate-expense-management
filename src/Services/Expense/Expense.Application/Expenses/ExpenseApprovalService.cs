namespace Expense.Application.Expenses;

using BuildingBlocks.Application.Abstractions;
using Expense.Application.Abstractions;
using Expense.Domain.Expenses;
using FluentValidation;

/// <summary>Approval decisions. Which role may decide at which stage is enforced by the Expense aggregate.</summary>
public sealed class ExpenseApprovalService(
    IExpenseRepository repository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IValidator<RejectExpenseRequest> rejectValidator) : IExpenseApprovalService
{
    public async Task<ExpenseDetailDto> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        var (expense, approver) = await LoadForDecisionAsync(id, cancellationToken);

        expense.Approve(approver, timeProvider.GetUtcNow().UtcDateTime);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return expense.ToDetailDto();
    }

    public async Task<ExpenseDetailDto> RejectAsync(Guid id, RejectExpenseRequest request, CancellationToken cancellationToken)
    {
        await rejectValidator.ValidateAndThrowAsync(request, cancellationToken);
        var (expense, approver) = await LoadForDecisionAsync(id, cancellationToken);

        expense.Reject(approver, request.Reason, timeProvider.GetUtcNow().UtcDateTime);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return expense.ToDetailDto();
    }

    private async Task<(Expense Expense, Approver Approver)> LoadForDecisionAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var expense = await repository.GetVisibleAsync(id, currentUser, userId, cancellationToken);
        var approver = new Approver(userId, currentUser.Name ?? string.Empty, currentUser.Roles);

        return (expense, approver);
    }
}
