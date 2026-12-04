namespace Expense.Infrastructure.ExchangeRates;

using Expense.Application.Abstractions;
using Expense.Domain.Expenses;

/// <summary>
/// Fixed rates read from the "ExchangeRates" configuration section (for example ExchangeRates:USD = 34.00).
/// Stands in for a real rate service; every foreign currency must have a rate, which is checked at startup.
/// </summary>
public sealed class ConfiguredExchangeRateProvider : IExchangeRateProvider
{
    public const string SectionName = "ExchangeRates";

    private readonly Dictionary<Currency, decimal> _rates;

    public ConfiguredExchangeRateProvider(IReadOnlyDictionary<Currency, decimal> rates)
    {
        ArgumentNullException.ThrowIfNull(rates);

        foreach (var currency in Enum.GetValues<Currency>().Where(c => c != Currency.TRY))
        {
            if (!rates.TryGetValue(currency, out var rate) || rate <= 0)
            {
                throw new InvalidOperationException(
                    $"A positive exchange rate for {currency} must be configured in '{SectionName}:{currency}'.");
            }
        }

        _rates = new Dictionary<Currency, decimal>(rates) { [Currency.TRY] = 1m };
    }

    public Task<decimal> GetRateToTryAsync(Currency currency, CancellationToken cancellationToken) =>
        _rates.TryGetValue(currency, out var rate)
            ? Task.FromResult(rate)
            : throw new InvalidOperationException($"No exchange rate is configured for {currency}.");
}
