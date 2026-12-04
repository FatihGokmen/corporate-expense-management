namespace Expense.Application.Expenses;

using Expense.Domain.Expenses;

public static class ExpenseMappings
{
    public static ExpenseSummaryDto ToSummaryDto(this Expense expense) => new(
        expense.Id,
        expense.RequesterId,
        expense.RequesterName,
        expense.Category,
        expense.Amount.Amount,
        expense.Amount.Currency,
        expense.AmountInTry,
        expense.Status,
        expense.Stage,
        expense.CreatedAt,
        expense.SubmittedAt);

    public static ExpenseDetailDto ToDetailDto(this Expense expense) => new(
        expense.Id,
        expense.RequesterId,
        expense.RequesterName,
        expense.Category,
        expense.Amount.Amount,
        expense.Amount.Currency,
        expense.Description,
        expense.AmountInTry,
        expense.ExchangeRate,
        expense.Status,
        expense.Stage,
        expense.RejectionReason,
        expense.CreatedAt,
        expense.SubmittedAt,
        [.. expense.History.OrderBy(h => h.DecidedAt).Select(ToDto)]);

    public static InternalExpenseDto ToInternalDto(this Expense expense) => new(
        expense.Id,
        expense.TenantId,
        expense.RequesterId,
        expense.RequesterName,
        expense.Category,
        expense.Amount.Amount,
        expense.Amount.Currency,
        expense.AmountInTry,
        expense.Status,
        expense.RejectionReason);

    private static ApprovalHistoryDto ToDto(ApprovalHistoryEntry entry) => new(
        entry.Stage,
        entry.Decision,
        entry.ActorId,
        entry.ActorName,
        entry.Reason,
        entry.DecidedAt);
}
