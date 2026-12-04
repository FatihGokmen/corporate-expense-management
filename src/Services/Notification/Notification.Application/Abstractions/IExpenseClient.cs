namespace Notification.Application.Abstractions;

/// <summary>Reads expense details from the Expense service.</summary>
public interface IExpenseClient
{
    /// <summary>Returns null when the expense does not exist (for example it was deleted after the event).</summary>
    Task<ExpenseDetails?> GetAsync(Guid tenantId, Guid expenseId, CancellationToken cancellationToken);
}

public sealed record ExpenseDetails(
    Guid Id,
    Guid RequesterId,
    string RequesterName,
    string Category,
    decimal Amount,
    string Currency,
    decimal? AmountInTry,
    string Status,
    string? RejectionReason);
