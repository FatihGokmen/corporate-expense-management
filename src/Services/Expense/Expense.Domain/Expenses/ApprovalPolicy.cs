namespace Expense.Domain.Expenses;

public static class ApprovalPolicy
{
    public const decimal AdminApprovalThresholdTry = 5000m;

    public static bool RequiresAdminApproval(decimal amountInTry) => amountInTry > AdminApprovalThresholdTry;
}
