namespace Expense.Tests.Domain;

using BuildingBlocks.Domain;
using Expense.Domain.Expenses;

public class MoneyTests
{
    [Fact]
    public void Positive_amount_with_two_decimals_is_valid()
    {
        var money = new Money(1250.75m, Currency.USD);

        Assert.Equal(1250.75m, money.Amount);
        Assert.Equal(Currency.USD, money.Currency);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Zero_or_negative_amount_is_rejected(decimal amount)
    {
        var ex = Assert.Throws<DomainException>(() => new Money(amount, Currency.TRY));

        Assert.Equal(ExpenseErrors.InvalidAmount, ex.Code);
    }

    [Fact]
    public void Amount_with_more_than_two_decimals_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => new Money(10.555m, Currency.TRY));

        Assert.Equal(ExpenseErrors.InvalidAmount, ex.Code);
    }
}
