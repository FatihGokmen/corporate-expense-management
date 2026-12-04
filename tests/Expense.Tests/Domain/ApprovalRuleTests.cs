namespace Expense.Tests.Domain;

using BuildingBlocks.Domain;
using Expense.Domain.Expenses;
using Expense.Domain.Expenses.Events;

public class ApprovalRuleTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Requester = Guid.NewGuid();

    private static readonly Approver Hr = new(Guid.NewGuid(), "Hande HR", new HashSet<string> { "HR" });
    private static readonly Approver Admin = new(Guid.NewGuid(), "Ali Admin", new HashSet<string> { "Admin" });
    private static readonly Approver HrAndAdmin = new(Guid.NewGuid(), "Yasemin Manager", new HashSet<string> { "HR", "Admin" });
    private static readonly Approver Personnel = new(Guid.NewGuid(), "Mehmet", new HashSet<string> { "Personnel" });

    private static Expense Submitted(decimal amount, Currency currency = Currency.TRY, decimal rate = 1m)
    {
        var expense = Expense.Create(Requester, "Ayse Yilmaz", ExpenseCategory.Supplies, new Money(amount, currency), "Ergonomic chairs for the new office");
        expense.Submit(Requester, rate, Now);
        expense.ClearDomainEvents();
        return expense;
    }

    [Fact]
    public void Exactly_5000_try_is_approved_by_hr_alone()
    {
        var expense = Submitted(5000m);

        expense.Approve(Hr, Now);

        Assert.Equal(ExpenseStatus.Approved, expense.Status);
        Assert.Equal(ApprovalStage.Completed, expense.Stage);
        var approved = Assert.IsType<ExpenseApprovedDomainEvent>(Assert.Single(expense.DomainEvents));
        Assert.Equal(Hr.UserId, approved.ApprovedBy);
    }

    [Fact]
    public void Amount_5000_01_try_requires_admin_after_hr()
    {
        var expense = Submitted(5000.01m);

        expense.Approve(Hr, Now);

        Assert.Equal(ExpenseStatus.Pending, expense.Status);
        Assert.Equal(ApprovalStage.AwaitingAdmin, expense.Stage);
        Assert.Equal(Hr.UserId, expense.HrApproverId);
        Assert.Empty(expense.DomainEvents);

        expense.Approve(Admin, Now);

        Assert.Equal(ExpenseStatus.Approved, expense.Status);
        Assert.Equal(ApprovalStage.Completed, expense.Stage);
        Assert.IsType<ExpenseApprovedDomainEvent>(Assert.Single(expense.DomainEvents));
    }

    [Fact]
    public void Usd_150_with_rate_34_becomes_5100_try_and_requires_admin()
    {
        var expense = Submitted(150m, Currency.USD, 34m);

        Assert.Equal(5100m, expense.AmountInTry);
        Assert.Equal(34m, expense.ExchangeRate);

        expense.Approve(Hr, Now);

        Assert.Equal(ApprovalStage.AwaitingAdmin, expense.Stage);
    }

    [Fact]
    public void Requester_cannot_approve_own_expense()
    {
        var expense = Submitted(100m);
        var requesterAsHr = new Approver(Requester, "Ayse Yilmaz", new HashSet<string> { "HR", "Personnel" });

        var ex = Assert.Throws<DomainException>(() => expense.Approve(requesterAsHr, Now));

        Assert.Equal(ExpenseErrors.SelfApproval, ex.Code);
    }

    [Fact]
    public void Personnel_cannot_approve()
    {
        var expense = Submitted(100m);

        var ex = Assert.Throws<DomainException>(() => expense.Approve(Personnel, Now));

        Assert.Equal(ExpenseErrors.ApproverRoleRequired, ex.Code);
    }

    [Fact]
    public void Admin_cannot_approve_at_hr_stage()
    {
        var expense = Submitted(100m);

        var ex = Assert.Throws<DomainException>(() => expense.Approve(Admin, Now));

        Assert.Equal(ExpenseErrors.ApproverRoleRequired, ex.Code);
        Assert.Equal(ApprovalStage.AwaitingHr, expense.Stage);
    }

    [Fact]
    public void Hr_cannot_approve_at_admin_stage()
    {
        var expense = Submitted(8000m);
        expense.Approve(Hr, Now);
        var anotherHr = new Approver(Guid.NewGuid(), "Another HR", new HashSet<string> { "HR" });

        var ex = Assert.Throws<DomainException>(() => expense.Approve(anotherHr, Now));

        Assert.Equal(ExpenseErrors.ApproverRoleRequired, ex.Code);
    }

    [Fact]
    public void Same_person_with_hr_and_admin_roles_cannot_approve_both_stages()
    {
        var expense = Submitted(8000m);
        expense.Approve(HrAndAdmin, Now);

        var ex = Assert.Throws<DomainException>(() => expense.Approve(HrAndAdmin, Now));

        Assert.Equal(ExpenseErrors.SameApprover, ex.Code);
        Assert.Equal(ApprovalStage.AwaitingAdmin, expense.Stage);
    }

    [Fact]
    public void Reject_requires_reason_of_at_least_10_chars()
    {
        var expense = Submitted(100m);

        var ex = Assert.Throws<DomainException>(() => expense.Reject(Hr, "too short", Now));
        Assert.Equal(ExpenseErrors.RejectionReasonTooShort, ex.Code);

        var padded = Assert.Throws<DomainException>(() => expense.Reject(Hr, "   too short   ", Now));
        Assert.Equal(ExpenseErrors.RejectionReasonTooShort, padded.Code);

        expense.Reject(Hr, "no receipt", Now);
        Assert.Equal(ExpenseStatus.Rejected, expense.Status);
        Assert.Equal("no receipt", expense.RejectionReason);
    }

    [Fact]
    public void Reject_at_admin_stage_by_admin_sets_rejected_and_raises_event()
    {
        var expense = Submitted(8000m);
        expense.Approve(Hr, Now);

        expense.Reject(Admin, "Budget for this quarter is exhausted", Now);

        Assert.Equal(ExpenseStatus.Rejected, expense.Status);
        Assert.Equal(ApprovalStage.Completed, expense.Stage);
        Assert.Equal("Budget for this quarter is exhausted", expense.RejectionReason);
        var rejected = Assert.IsType<ExpenseRejectedDomainEvent>(Assert.Single(expense.DomainEvents));
        Assert.Equal(Admin.UserId, rejected.RejectedBy);
        Assert.Equal("Budget for this quarter is exhausted", rejected.Reason);
        Assert.Equal(expense.Id, rejected.ExpenseId);
    }

    [Fact]
    public void Approve_after_final_state_is_invalid_transition()
    {
        var approved = Submitted(100m);
        approved.Approve(Hr, Now);

        var rejected = Submitted(100m);
        rejected.Reject(Hr, "Missing invoice copy", Now);

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, Assert.Throws<DomainException>(() => approved.Approve(Hr, Now)).Code);
        Assert.Equal(ExpenseErrors.InvalidStatusTransition, Assert.Throws<DomainException>(() => rejected.Approve(Hr, Now)).Code);
        Assert.Equal(ExpenseErrors.InvalidStatusTransition, Assert.Throws<DomainException>(() => approved.Reject(Hr, "Changed my mind about it", Now)).Code);
    }

    [Fact]
    public void Draft_cannot_be_approved()
    {
        var draft = Expense.Create(Requester, "Ayse", ExpenseCategory.Other, new Money(10m, Currency.TRY), "Coffee for the team meeting");

        var ex = Assert.Throws<DomainException>(() => draft.Approve(Hr, Now));

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, ex.Code);
    }

    [Fact]
    public void History_records_each_decision()
    {
        var expense = Submitted(8000m);

        expense.Approve(Hr, Now);
        expense.Approve(Admin, Now.AddHours(1));

        Assert.Collection(
            expense.History,
            first =>
            {
                Assert.Equal(ApprovalStage.AwaitingHr, first.Stage);
                Assert.Equal(ApprovalDecision.Approved, first.Decision);
                Assert.Equal(Hr.UserId, first.ActorId);
                Assert.Equal("Hande HR", first.ActorName);
                Assert.Equal(Now, first.DecidedAt);
            },
            second =>
            {
                Assert.Equal(ApprovalStage.AwaitingAdmin, second.Stage);
                Assert.Equal(ApprovalDecision.Approved, second.Decision);
                Assert.Equal(Admin.UserId, second.ActorId);
                Assert.Equal(Now.AddHours(1), second.DecidedAt);
            });
    }
}
