namespace Expense.Domain.Expenses;

public static class ExpenseErrors
{
    public const string DescriptionTooShort = "expense.description_too_short";
    public const string InvalidStatusTransition = "expense.invalid_status_transition";
    public const string NotOwner = "expense.not_owner";
    public const string SelfApproval = "expense.self_approval";
    public const string SameApprover = "expense.same_approver";
    public const string ApproverRoleRequired = "expense.approver_role_required";
    public const string RejectionReasonTooShort = "expense.rejection_reason_too_short";
    public const string InvalidAmount = "expense.invalid_amount";
}
