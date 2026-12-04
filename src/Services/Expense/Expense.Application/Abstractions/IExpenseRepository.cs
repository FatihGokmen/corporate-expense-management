namespace Expense.Application.Abstractions;

using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Paging;
using Expense.Application.Expenses;
using Expense.Domain.Expenses;

public interface IExpenseRepository : IRepository<Expense>
{
    Task<Expense?> GetWithHistoryAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<Expense>> SearchAsync(ExpenseSearchCriteria criteria, CancellationToken cancellationToken);
}
