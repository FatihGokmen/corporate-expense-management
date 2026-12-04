using BuildingBlocks.Domain;

namespace Expense.Domain.Expenses;

public sealed record Money
{
    public Money(decimal amount, Currency currency)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            throw new DomainException(
                ExpenseErrors.InvalidAmount,
                "Amount must be greater than zero and have at most two decimal places.");
        }

        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }
}
