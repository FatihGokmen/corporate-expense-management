namespace Expense.IntegrationEvents;

/// <summary>
/// Messages published by the Expense service. This project is the only code shared between services,
/// so changes here must stay backwards compatible.
/// </summary>
public static class ExpenseEventNames
{
    public const string Exchange = "expense.events";

    public const string Created = "expense.created";
    public const string Approved = "expense.approved";
    public const string Rejected = "expense.rejected";
}

/// <summary>Published when a request is submitted for approval (Draft → Pending).</summary>
public sealed record ExpenseCreated(
    Guid ExpenseId,
    Guid RequesterId,
    string RequesterName,
    decimal Amount,
    string Currency,
    decimal AmountInTry,
    string Category);

public sealed record ExpenseApproved(Guid ExpenseId, Guid RequesterId, Guid ApprovedBy);

public sealed record ExpenseRejected(Guid ExpenseId, Guid RequesterId, Guid RejectedBy, string Reason);
