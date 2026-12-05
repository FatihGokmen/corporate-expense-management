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
    public void Hr_approval_of_5000_01_try_moves_to_admin_stage_without_event()
    {
        var expense = Submitted(5000.01m);

        expense.Approve(Hr, Now);

        Assert.Equal(ExpenseStatus.Pending, expense.Status);
        Assert.Equal(ApprovalStage.AwaitingAdmin, expense.Stage);
        Assert.Equal(Hr.UserId, expense.HrApproverId);
        Assert.Empty(expense.DomainEvents);
    }

    [Fact]
    public void Admin_approval_after_hr_completes_and_raises_event()
    {
        var expense = Submitted(5000.01m);
        expense.Approve(Hr, Now);

        expense.Approve(Admin, Now);

        Assert.Equal(ExpenseStatus.Approved, expense.Status);
        Assert.Equal(ApprovalStage.Completed, expense.Stage);
        Assert.IsType<ExpenseApprovedDomainEvent>(Assert.Single(expense.DomainEvents));
    }

    [Fact]
    public void Usd_150_with_rate_34_is_stored_as_5100_try()
    {
        var expense = Submitted(150m, Currency.USD, 34m);

        Assert.Equal(5100m, expense.AmountInTry);
        Assert.Equal(34m, expense.ExchangeRate);
    }

    [Fact]
    public void Usd_150_with_rate_34_requires_admin_after_hr()
    {
        var expense = Submitted(150m, Currency.USD, 34m);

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
    public void Reject_with_9_char_reason_is_refused()
    {
        var expense = Submitted(100m);

        var ex = Assert.Throws<DomainException>(() => expense.Reject(Hr, "too short", Now));

        Assert.Equal(ExpenseErrors.RejectionReasonTooShort, ex.Code);
    }

    [Fact]
    public void Reject_reason_is_measured_after_trimming()
    {
        var expense = Submitted(100m);

        var ex = Assert.Throws<DomainException>(() => expense.Reject(Hr, "   too short   ", Now));

        Assert.Equal(ExpenseErrors.RejectionReasonTooShort, ex.Code);
    }

    [Fact]
    public void Reject_with_10_char_reason_rejects_expense()
    {
        var expense = Submitted(100m);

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
    public void Approved_expense_cannot_be_approved_again()
    {
        var approved = Submitted(100m);
        approved.Approve(Hr, Now);

        var ex = Assert.Throws<DomainException>(() => approved.Approve(Hr, Now));

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, ex.Code);
    }

    [Fact]
    public void Approved_expense_cannot_be_rejected()
    {
        var approved = Submitted(100m);
        approved.Approve(Hr, Now);

        var ex = Assert.Throws<DomainException>(() => approved.Reject(Hr, "Changed my mind about it", Now));

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, ex.Code);
    }

    [Fact]
    public void Rejected_expense_cannot_be_approved()
    {
        var rejected = Submitted(100m);
        rejected.Reject(Hr, "Missing invoice copy", Now);

        var ex = Assert.Throws<DomainException>(() => rejected.Approve(Hr, Now));

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, ex.Code);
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

    [Fact]
    public void History_entries_belong_to_the_tenant_of_the_expense()
    {
        var tenantId = Guid.NewGuid();
        var expense = Submitted(100m);
        expense.AssignTenant(tenantId);

        expense.Reject(Hr, "Receipt is missing for this one", Now);

        var entry = Assert.Single(expense.History);
        Assert.Equal(tenantId, entry.TenantId);
        Assert.False(entry.IsDeleted);
    }
}
