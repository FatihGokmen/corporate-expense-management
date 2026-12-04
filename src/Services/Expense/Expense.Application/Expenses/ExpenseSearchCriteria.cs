namespace Expense.Application.Expenses;

using BuildingBlocks.Application.Paging;
using Expense.Domain.Expenses;

/// <summary>
/// Filters for listing expenses.
/// <list type="bullet">
/// <item><see cref="From"/> / <see cref="To"/>: inclusive UTC days on the creation date.</item>
/// <item><see cref="OnlyRequesterId"/>: when set, only that person's expenses.</item>
/// <item>When not set, drafts of anyone other than <see cref="ViewerId"/> are excluded.</item>
/// </list>
/// Results are ordered by creation date, newest first.
/// </summary>
public sealed record ExpenseSearchCriteria(
    DateOnly? From,
    DateOnly? To,
    ExpenseStatus? Status,
    ExpenseCategory? Category,
    Guid? OnlyRequesterId,
    Guid ViewerId,
    PageRequest Page);
