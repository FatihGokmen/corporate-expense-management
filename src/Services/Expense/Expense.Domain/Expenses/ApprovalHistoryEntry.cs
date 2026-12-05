using BuildingBlocks.Domain;

namespace Expense.Domain.Expenses;

public sealed class ApprovalHistoryEntry : TenantChildEntity
{
    internal ApprovalHistoryEntry(
        Guid expenseId,
        Guid tenantId,
        ApprovalStage stage,
        ApprovalDecision decision,
        Approver approver,
        string? reason,
        DateTime decidedAtUtc)
    {
        ExpenseId = expenseId;
        Stage = stage;
        Decision = decision;
        ActorId = approver.UserId;
        ActorName = approver.Name;
        Reason = reason;
        DecidedAt = decidedAtUtc;
        if (tenantId != Guid.Empty)
        {
            AssignTenant(tenantId);
        }
    }

    private ApprovalHistoryEntry()
    {
        ActorName = string.Empty;
    }

    public Guid ExpenseId { get; private set; }

    public ApprovalStage Stage { get; private set; }

    public ApprovalDecision Decision { get; private set; }

    public Guid ActorId { get; private set; }

    public string ActorName { get; private set; }

    public string? Reason { get; private set; }

    public DateTime DecidedAt { get; private set; }
}
