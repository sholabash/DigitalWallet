using DigitalWallet.Application.Abstractions;

namespace DigitalWallet.Infrastructure.Exchange;

/// <summary>
/// Demo exchange rates, fixed in code. Every currency is defined against the euro,
/// and any pair is calculated through it ("cross rate"): GBP -> NGN = NGN per EUR / GBP per EUR.
/// To use live rates, write another IExchangeRateProvider and register it instead - nothing else changes.
/// </summary>
internal sealed class FixedExchangeRateProvider : IExchangeRateProvider
{
    private static readonly Dictionary<string, decimal> UnitsPerEuro = new()
    {
        ["EUR"] = 1m,
        ["USD"] = 1.08m,
        ["GBP"] = 0.85m,
        ["NGN"] = 1650m
    };

    public decimal GetRate(string fromCurrency, string toCurrency)
    {
        if (!UnitsPerEuro.TryGetValue(fromCurrency, out var fromPerEuro) ||
            !UnitsPerEuro.TryGetValue(toCurrency, out var toPerEuro))
        {
            throw new NotSupportedException($"No exchange rate from {fromCurrency} to {toCurrency}.");
        }

        // 6 decimal places is the usual precision for FX rates.
        return Math.Round(toPerEuro / fromPerEuro, 6, MidpointRounding.ToEven);
    }
}
