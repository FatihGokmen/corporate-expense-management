namespace Expense.Infrastructure.Persistence.Repositories;

using BuildingBlocks.Application.Paging;
using BuildingBlocks.Infrastructure.Persistence;
using Expense.Application.Abstractions;
using Expense.Application.Expenses;
using Expense.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

internal sealed class ExpenseRepository(ExpenseDbContext context)
    : EfRepository<Expense, ExpenseDbContext>(context), IExpenseRepository
{
    public Task<Expense?> GetWithHistoryAsync(Guid id, CancellationToken cancellationToken) =>
        Set.Include(e => e.History).FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<PagedResult<Expense>> SearchAsync(ExpenseSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Set.AsNoTracking();

        query = criteria.OnlyRequesterId is { } requesterId
            ? query.Where(e => e.RequesterId == requesterId)
            : query.Where(e => e.Status != ExpenseStatus.Draft || e.RequesterId == criteria.ViewerId);

        if (criteria.Status is { } status)
        {
            query = query.Where(e => e.Status == status);
        }

        if (criteria.Category is { } category)
        {
            query = query.Where(e => e.Category == category);
        }

        if (criteria.From is { } from)
        {
            var fromUtc = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(e => e.CreatedAt >= fromUtc);
        }

        if (criteria.To is { } to)
        {
            var beforeUtc = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(e => e.CreatedAt < beforeUtc);
        }

        var page = criteria.Page;
        var totalCount = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Expense>(items, page.Page, page.PageSize, totalCount);
    }
}
