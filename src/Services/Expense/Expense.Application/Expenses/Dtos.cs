namespace Expense.Application.Expenses;

using BuildingBlocks.Application.Paging;
using Expense.Domain.Expenses;

/// <summary>Fields shared by create and update requests, so both are validated by the same rules.</summary>
public interface IExpenseDetailsRequest
{
    ExpenseCategory? Category { get; }

    decimal Amount { get; }

    Currency? Currency { get; }

    string Description { get; }
}

// Category and currency are nullable so that a missing value is reported instead of silently becoming the first enum member.
public sealed record CreateExpenseRequest(ExpenseCategory? Category, decimal Amount, Currency? Currency, string Description)
    : IExpenseDetailsRequest;

public sealed record UpdateExpenseRequest(ExpenseCategory? Category, decimal Amount, Currency? Currency, string Description)
    : IExpenseDetailsRequest;

public sealed record RejectExpenseRequest(string Reason);

public sealed record ExpenseListQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    ExpenseStatus? Status = null,
    ExpenseCategory? Category = null,
    int Page = 1,
    int PageSize = PageRequest.DefaultPageSize);

public sealed record ExpenseSummaryDto(
    Guid Id,
    Guid RequesterId,
    string RequesterName,
    ExpenseCategory Category,
    decimal Amount,
    Currency Currency,
    decimal? AmountInTry,
    ExpenseStatus Status,
    ApprovalStage Stage,
    DateTime CreatedAt,
    DateTime? SubmittedAt);

public sealed record ApprovalHistoryDto(
    ApprovalStage Stage,
    ApprovalDecision Decision,
    Guid ActorId,
    string ActorName,
    string? Reason,
    DateTime DecidedAt);

public sealed record ExpenseDetailDto(
    Guid Id,
    Guid RequesterId,
    string RequesterName,
    ExpenseCategory Category,
    decimal Amount,
    Currency Currency,
    string Description,
    decimal? AmountInTry,
    decimal? ExchangeRate,
    ExpenseStatus Status,
    ApprovalStage Stage,
    string? RejectionReason,
    DateTime CreatedAt,
    DateTime? SubmittedAt,
    IReadOnlyList<ApprovalHistoryDto> History);

/// <summary>Detail returned to other services (Notification) through the internal endpoint.</summary>
public sealed record InternalExpenseDto(
    Guid Id,
    Guid TenantId,
    Guid RequesterId,
    string RequesterName,
    ExpenseCategory Category,
    decimal Amount,
    Currency Currency,
    decimal? AmountInTry,
    ExpenseStatus Status,
    string? RejectionReason);
