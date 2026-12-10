using System.Globalization;

namespace DigitalWallet.Web.Services;

/// <summary>Formatting helpers for money and the currencies the API supports.</summary>
public static class Money
{
    public static readonly string[] Currencies = ["EUR", "GBP", "USD", "NGN"];

    /// <summary>12345.5 + "EUR" becomes "€12,345.50". Invariant culture: same output in every browser.</summary>
    public static string Format(decimal amount, string currency)
    {
        var number = amount.ToString("N2", CultureInfo.InvariantCulture);
        return currency switch
        {
            "EUR" => "€" + number,
            "GBP" => "£" + number,
            "USD" => "$" + number,
            "NGN" => "₦" + number,
            _ => $"{number} {currency}"
        };
    }

    public static string Name(string currency) => currency switch
    {
        "EUR" => "Euro",
        "GBP" => "British pound",
        "USD" => "US dollar",
        "NGN" => "Nigerian naira",
        _ => currency
    };
}
