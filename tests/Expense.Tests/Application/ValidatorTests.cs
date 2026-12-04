namespace Expense.Tests.Application;

using Expense.Application.Expenses;
using Expense.Application.Expenses.Validators;
using Expense.Domain.Expenses;

public class ValidatorTests
{
    private const string Description20 = "12345678901234567890";

    [Fact]
    public void Validator_rejects_19_char_description()
    {
        var result = new CreateExpenseRequestValidator().Validate(
            new CreateExpenseRequest(ExpenseCategory.Travel, 10m, Currency.TRY, Description20[..19]));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.Description));
    }

    [Fact]
    public void Validator_accepts_20_char_description()
    {
        var result = new CreateExpenseRequestValidator().Validate(
            new CreateExpenseRequest(ExpenseCategory.Travel, 10m, Currency.TRY, Description20));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validator_requires_category()
    {
        var result = new CreateExpenseRequestValidator().Validate(new CreateExpenseRequest(null, 10m, Currency.TRY, Description20));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.Category));
    }

    [Fact]
    public void Validator_requires_currency()
    {
        var result = new CreateExpenseRequestValidator().Validate(new CreateExpenseRequest(ExpenseCategory.Travel, 10m, null, Description20));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.Currency));
    }

    [Fact]
    public void Validator_rejects_zero_amount()
    {
        var result = new CreateExpenseRequestValidator().Validate(new CreateExpenseRequest(ExpenseCategory.Travel, 0m, Currency.TRY, Description20));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateExpenseRequest.Amount));
    }

    [Fact]
    public void Validator_rejects_undefined_enum_values()
    {
        var result = new UpdateExpenseRequestValidator().Validate(
            new UpdateExpenseRequest((ExpenseCategory)99, 10m, (Currency)42, Description20));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateExpenseRequest.Category));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateExpenseRequest.Currency));
    }

    [Fact]
    public void Validator_rejects_from_after_to()
    {
        var result = new ExpenseListQueryValidator().Validate(
            new ExpenseListQuery(From: new DateOnly(2026, 12, 5), To: new DateOnly(2026, 12, 4)));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validator_rejects_page_size_101()
    {
        var validator = new ExpenseListQueryValidator();

        Assert.False(validator.Validate(new ExpenseListQuery(PageSize: 101)).IsValid);
        Assert.True(validator.Validate(new ExpenseListQuery(PageSize: 100)).IsValid);
    }

    [Fact]
    public void Reject_reason_needs_at_least_10_chars_after_trimming()
    {
        var validator = new RejectExpenseRequestValidator();

        Assert.False(validator.Validate(new RejectExpenseRequest("  123456789  ")).IsValid);
        Assert.True(validator.Validate(new RejectExpenseRequest("1234567890")).IsValid);
    }
}
