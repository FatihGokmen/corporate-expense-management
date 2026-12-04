namespace Expense.Application.Abstractions;

using Expense.Domain.Expenses;

public interface IExchangeRateProvider
{
    /// <summary>How many TRY one unit of <paramref name="currency"/> is worth. TRY itself is 1.</summary>
    Task<decimal> GetRateToTryAsync(Currency currency, CancellationToken cancellationToken);
}
