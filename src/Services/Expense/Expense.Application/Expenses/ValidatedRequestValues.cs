namespace Expense.Application.Expenses;

using Expense.Domain.Expenses;

/// <summary>
/// Reads the values of a request that has already passed its validator. A missing value here means
/// the validator was skipped, which is a programming error rather than bad input.
/// </summary>
internal static class ValidatedRequestValues
{
    public static ExpenseCategory ValidatedCategory(this IExpenseDetailsRequest request) =>
        request.Category ?? throw new InvalidOperationException("The request was not validated: category is missing.");

    public static Money ValidatedAmount(this IExpenseDetailsRequest request) =>
        new(request.Amount, request.Currency ?? throw new InvalidOperationException("The request was not validated: currency is missing."));
}
