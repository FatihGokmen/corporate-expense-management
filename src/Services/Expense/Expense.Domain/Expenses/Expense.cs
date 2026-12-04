using BuildingBlocks.Domain;
using Expense.Domain.Expenses.Events;

namespace Expense.Domain.Expenses;

public sealed class Expense : TenantEntity
{
    public const int DescriptionMinLength = 20;
    public const int RejectionReasonMinLength = 10;

    private readonly List<ApprovalHistoryEntry> _history = [];

    private Expense(Guid requesterId, string requesterName, ExpenseCategory category, Money amount, string description)
    {
        RequesterId = requesterId;
        RequesterName = requesterName;
        Category = category;
        Amount = amount;
        Description = description;
        Status = ExpenseStatus.Draft;
        Stage = ApprovalStage.None;
    }

    private Expense()
    {
        RequesterName = string.Empty;
        Description = string.Empty;
        Amount = null!;
    }

    public Guid RequesterId { get; private set; }

    public string RequesterName { get; private set; }

    public ExpenseCategory Category { get; private set; }

    public Money Amount { get; private set; }

    public string Description { get; private set; }

    public ExpenseStatus Status { get; private set; }

    public ApprovalStage Stage { get; private set; }

    public decimal? AmountInTry { get; private set; }

    public decimal? ExchangeRate { get; private set; }

    public DateTime? SubmittedAt { get; private set; }

    public string? RejectionReason { get; private set; }

    public Guid? HrApproverId { get; private set; }

    public IReadOnlyCollection<ApprovalHistoryEntry> History => _history.AsReadOnly();

    public static Expense Create(
        Guid requesterId,
        string requesterName,
        ExpenseCategory category,
        Money amount,
        string description)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(requesterName);

        return new Expense(requesterId, requesterName, category, amount, NormalizeDescription(description));
    }

    public void Update(Guid actorId, ExpenseCategory category, Money amount, string description)
    {
        ArgumentNullException.ThrowIfNull(amount);
        EnsureOwner(actorId);
        EnsureStatus(ExpenseStatus.Draft);

        Category = category;
        Amount = amount;
        Description = NormalizeDescription(description);
    }

    /// <summary>
    /// Lets the caller validate a submit before doing expensive work such as fetching the exchange rate.
    /// </summary>
    public void EnsureCanSubmit(Guid actorId)
    {
        EnsureOwner(actorId);
        EnsureStatus(ExpenseStatus.Draft);
    }

    public void Submit(Guid actorId, decimal rateToTry, DateTime nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rateToTry);
        EnsureCanSubmit(actorId);

        ExchangeRate = rateToTry;
        AmountInTry = Math.Round(Amount.Amount * rateToTry, 2, MidpointRounding.AwayFromZero);
        SubmittedAt = nowUtc;
        Status = ExpenseStatus.Pending;
        Stage = ApprovalStage.AwaitingHr;

        Raise(new ExpenseSubmittedDomainEvent(Id, TenantId, nowUtc));
    }

    public void Approve(Approver approver, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(approver);
        EnsureCanDecide(approver);

        var stage = Stage;
        _history.Add(new ApprovalHistoryEntry(Id, stage, ApprovalDecision.Approved, approver, null, nowUtc));

        if (stage == ApprovalStage.AwaitingHr && ApprovalPolicy.RequiresAdminApproval(SubmittedAmountInTry))
        {
            HrApproverId = approver.UserId;
            Stage = ApprovalStage.AwaitingAdmin;
            return;
        }

        if (stage == ApprovalStage.AwaitingHr)
        {
            HrApproverId = approver.UserId;
        }

        Status = ExpenseStatus.Approved;
        Stage = ApprovalStage.Completed;
        Raise(new ExpenseApprovedDomainEvent(Id, TenantId, approver.UserId, nowUtc));
    }

    public void Reject(Approver approver, string reason, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(approver);
        EnsureCanDecide(approver);

        var trimmedReason = reason?.Trim() ?? string.Empty;
        if (trimmedReason.Length < RejectionReasonMinLength)
        {
            throw new DomainException(
                ExpenseErrors.RejectionReasonTooShort,
                $"Rejection reason must be at least {RejectionReasonMinLength} characters.");
        }

        _history.Add(new ApprovalHistoryEntry(Id, Stage, ApprovalDecision.Rejected, approver, trimmedReason, nowUtc));

        Status = ExpenseStatus.Rejected;
        Stage = ApprovalStage.Completed;
        RejectionReason = trimmedReason;
        Raise(new ExpenseRejectedDomainEvent(Id, TenantId, approver.UserId, trimmedReason, nowUtc));
    }

    public void Delete(Guid actorId, DateTime nowUtc)
    {
        EnsureOwner(actorId);
        EnsureStatus(ExpenseStatus.Draft);

        MarkDeleted(actorId, nowUtc);
    }

    // Set by Submit, so every pending expense has it; a missing value means the data is corrupt.
    private decimal SubmittedAmountInTry =>
        AmountInTry ?? throw new InvalidOperationException($"Expense {Id} is pending without a TRY amount.");

    private void EnsureCanDecide(Approver approver)
    {
        EnsureStatus(ExpenseStatus.Pending);

        if (approver.UserId == RequesterId)
        {
            throw new DomainException(ExpenseErrors.SelfApproval, "You cannot decide on your own expense.");
        }

        var requiredRole = Stage == ApprovalStage.AwaitingHr ? ApprovalPolicy.HrRole : ApprovalPolicy.AdminRole;
        if (!approver.Roles.Contains(requiredRole))
        {
            throw new DomainException(
                ExpenseErrors.ApproverRoleRequired,
                $"The {requiredRole} role is required at this approval stage.");
        }

        // Four-eyes principle: the admin stage must be decided by someone other than the HR approver.
        if (Stage == ApprovalStage.AwaitingAdmin && approver.UserId == HrApproverId)
        {
            throw new DomainException(
                ExpenseErrors.SameApprover,
                "The admin approval must be given by a different person than the HR approval.");
        }
    }

    private void EnsureOwner(Guid actorId)
    {
        if (actorId != RequesterId)
        {
            throw new DomainException(ExpenseErrors.NotOwner, "Only the requester can perform this action.");
        }
    }

    private void EnsureStatus(ExpenseStatus expected)
    {
        if (Status != expected)
        {
            throw new DomainException(
                ExpenseErrors.InvalidStatusTransition,
                $"This action is not allowed while the expense is {Status}.");
        }
    }

    private static string NormalizeDescription(string description)
    {
        var trimmed = description?.Trim() ?? string.Empty;
        if (trimmed.Length < DescriptionMinLength)
        {
            throw new DomainException(
                ExpenseErrors.DescriptionTooShort,
                $"Description must be at least {DescriptionMinLength} characters.");
        }

        return trimmed;
    }
}
