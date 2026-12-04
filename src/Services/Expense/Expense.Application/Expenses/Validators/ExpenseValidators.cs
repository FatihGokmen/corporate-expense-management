namespace Expense.Application.Expenses.Validators;

using BuildingBlocks.Application.Paging;
using Expense.Domain.Expenses;
using FluentValidation;

public abstract class ExpenseDetailsRequestValidator<T> : AbstractValidator<T>
    where T : IExpenseDetailsRequest
{
    public const int DescriptionMaxLength = 1000;

    protected ExpenseDetailsRequestValidator()
    {
        RuleFor(r => r.Category).NotNull().IsInEnum();
        RuleFor(r => r.Currency).NotNull().IsInEnum();
        RuleFor(r => r.Amount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
        RuleFor(r => r.Description)
            .Must(d => (d?.Trim().Length ?? 0) >= Expense.DescriptionMinLength)
            .WithMessage($"Description must be at least {Expense.DescriptionMinLength} characters.")
            .MaximumLength(DescriptionMaxLength);
    }
}

public sealed class CreateExpenseRequestValidator : ExpenseDetailsRequestValidator<CreateExpenseRequest>;

public sealed class UpdateExpenseRequestValidator : ExpenseDetailsRequestValidator<UpdateExpenseRequest>;

public sealed class RejectExpenseRequestValidator : AbstractValidator<RejectExpenseRequest>
{
    public const int ReasonMaxLength = 500;

    public RejectExpenseRequestValidator()
    {
        RuleFor(r => r.Reason)
            .Must(r => (r?.Trim().Length ?? 0) >= Expense.RejectionReasonMinLength)
            .WithMessage($"Rejection reason must be at least {Expense.RejectionReasonMinLength} characters.")
            .MaximumLength(ReasonMaxLength);
    }
}

public sealed class ExpenseListQueryValidator : AbstractValidator<ExpenseListQuery>
{
    public ExpenseListQueryValidator()
    {
        RuleFor(q => q.Status).IsInEnum();
        RuleFor(q => q.Category).IsInEnum();
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, PageRequest.MaxPageSize);
        RuleFor(q => q)
            .Must(q => q.From is null || q.To is null || q.From <= q.To)
            .WithName(nameof(ExpenseListQuery.From))
            .WithMessage("'From' must be on or before 'To'.");
    }
}
