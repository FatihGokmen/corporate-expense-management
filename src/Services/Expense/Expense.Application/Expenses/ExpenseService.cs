namespace Expense.Application.Expenses;

using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using BuildingBlocks.Application.Paging;
using Expense.Application.Abstractions;
using Expense.Domain.Expenses;
using FluentValidation;

public sealed class ExpenseService(
    IExpenseRepository repository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IExchangeRateProvider exchangeRates,
    TimeProvider timeProvider,
    IValidator<CreateExpenseRequest> createValidator,
    IValidator<UpdateExpenseRequest> updateValidator,
    IValidator<ExpenseListQuery> queryValidator) : IExpenseService
{
    public async Task<ExpenseDetailDto> CreateAsync(CreateExpenseRequest request, CancellationToken cancellationToken)
    {
        await createValidator.ValidateAndThrowAsync(request, cancellationToken);
        var userId = currentUser.RequireUserId();

        var expense = Expense.Create(
            userId,
            currentUser.Name ?? string.Empty,
            request.Category!.Value,
            new Money(request.Amount, request.Currency!.Value),
            request.Description);

        await repository.AddAsync(expense, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return expense.ToDetailDto();
    }

    public async Task<ExpenseDetailDto> UpdateAsync(Guid id, UpdateExpenseRequest request, CancellationToken cancellationToken)
    {
        await updateValidator.ValidateAndThrowAsync(request, cancellationToken);
        var userId = currentUser.RequireUserId();
        var expense = await repository.GetVisibleAsync(id, currentUser, userId, cancellationToken);

        expense.Update(
            userId,
            request.Category!.Value,
            new Money(request.Amount, request.Currency!.Value),
            request.Description);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return expense.ToDetailDto();
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var expense = await repository.GetVisibleAsync(id, currentUser, userId, cancellationToken);

        expense.Delete(userId, timeProvider.GetUtcNow().UtcDateTime);

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<ExpenseDetailDto> SubmitAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var expense = await repository.GetVisibleAsync(id, currentUser, userId, cancellationToken);

        var rate = await exchangeRates.GetRateToTryAsync(expense.Amount.Currency, cancellationToken);
        expense.Submit(userId, rate, timeProvider.GetUtcNow().UtcDateTime);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return expense.ToDetailDto();
    }

    public async Task<ExpenseDetailDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var expense = await repository.GetVisibleAsync(id, currentUser, userId, cancellationToken);

        return expense.ToDetailDto();
    }

    public async Task<PagedResult<ExpenseSummaryDto>> SearchAsync(ExpenseListQuery query, CancellationToken cancellationToken)
    {
        await queryValidator.ValidateAndThrowAsync(query, cancellationToken);
        var userId = currentUser.RequireUserId();

        var criteria = new ExpenseSearchCriteria(
            query.From,
            query.To,
            query.Status,
            query.Category,
            OnlyRequesterId: currentUser.SeesOnlyOwnExpenses() ? userId : null,
            ViewerId: userId,
            Page: new PageRequest(query.Page, query.PageSize).Normalize());

        var page = await repository.SearchAsync(criteria, cancellationToken);
        return page.Map(e => e.ToSummaryDto());
    }

    public async Task<InternalExpenseDto> GetInternalAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!currentUser.IsService)
        {
            throw new ForbiddenException("This endpoint is reserved for internal services.");
        }

        var expense = await repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Expense), id);

        return expense.ToInternalDto();
    }
}
