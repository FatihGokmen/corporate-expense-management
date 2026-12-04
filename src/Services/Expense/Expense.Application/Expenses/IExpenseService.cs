namespace Expense.Application.Expenses;

using BuildingBlocks.Application.Paging;

public interface IExpenseService
{
    Task<ExpenseDetailDto> CreateAsync(CreateExpenseRequest request, CancellationToken cancellationToken);

    Task<ExpenseDetailDto> UpdateAsync(Guid id, UpdateExpenseRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);

    Task<ExpenseDetailDto> SubmitAsync(Guid id, CancellationToken cancellationToken);

    Task<ExpenseDetailDto> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<ExpenseSummaryDto>> SearchAsync(ExpenseListQuery query, CancellationToken cancellationToken);

    /// <summary>For other services only; skips the per-user visibility rules (tenant isolation still applies).</summary>
    Task<InternalExpenseDto> GetInternalAsync(Guid id, CancellationToken cancellationToken);
}

public interface IExpenseApprovalService
{
    Task<ExpenseDetailDto> ApproveAsync(Guid id, CancellationToken cancellationToken);

    Task<ExpenseDetailDto> RejectAsync(Guid id, RejectExpenseRequest request, CancellationToken cancellationToken);
}
