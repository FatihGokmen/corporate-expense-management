namespace Expense.Application.Expenses;

using BuildingBlocks.Application;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using Expense.Application.Abstractions;
using Expense.Domain.Expenses;

/// <summary>
/// Who may see which expense:
/// <list type="bullet">
/// <item>Users who are only Personnel see their own expenses.</item>
/// <item>HR and Admin see every expense of the tenant except other people's drafts.</item>
/// </list>
/// An expense the caller may not see is reported as not found, so its existence is not revealed.
/// </summary>
internal static class ExpenseAccess
{
    public static Guid RequireUserId(this ICurrentUser user) =>
        user.UserId ?? throw new ForbiddenException("This operation requires a signed-in user.");

    /// <summary>The name is stored on expenses and approvals, so a token without it is not accepted.</summary>
    public static string RequireName(this ICurrentUser user) =>
        string.IsNullOrWhiteSpace(user.Name)
            ? throw new ForbiddenException("The access token does not carry the user's name.")
            : user.Name;

    public static bool SeesOnlyOwnExpenses(this ICurrentUser user) =>
        !user.IsInRole(Roles.Hr) && !user.IsInRole(Roles.Admin);

    public static bool CanView(this ICurrentUser user, Guid userId, Expense expense)
    {
        if (expense.RequesterId == userId)
        {
            return true;
        }

        return !user.SeesOnlyOwnExpenses() && expense.Status != ExpenseStatus.Draft;
    }

    public static async Task<Expense> GetVisibleAsync(
        this IExpenseRepository repository,
        Guid id,
        ICurrentUser user,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var expense = await repository.GetWithHistoryAsync(id, cancellationToken);

        return expense is not null && user.CanView(userId, expense)
            ? expense
            : throw new NotFoundException(nameof(Expense), id);
    }
}
