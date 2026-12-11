namespace DigitalWallet.Application.Abstractions;

/// <summary>
/// Where exchange rates come from. The demo uses fixed rates; in production you would
/// plug in a market-data feed (e.g. the European Central Bank) without changing any use case.
/// </summary>
public interface IExchangeRateProvider
{
    /// <summary>Units of <paramref name="toCurrency"/> you get for 1 unit of <paramref name="fromCurrency"/>.</summary>
    decimal GetRate(string fromCurrency, string toCurrency);
}
