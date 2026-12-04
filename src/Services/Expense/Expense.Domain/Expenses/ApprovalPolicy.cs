namespace Expense.Domain.Expenses;

public static class ApprovalPolicy
{
    public const decimal AdminApprovalThresholdTry = 5000m;

    public const string HrRole = "HR";

    public const string AdminRole = "Admin";

    public static bool RequiresAdminApproval(decimal amountInTry) => amountInTry > AdminApprovalThresholdTry;
}
