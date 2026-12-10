using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

/// <summary>ISO 4217 currency codes this wallet supports.</summary>
public static class CurrencyCode
{
    private static readonly HashSet<string> Supported = ["EUR", "GBP", "USD", "NGN"];

    public static string Normalize(string? currency)
    {
        var code = currency?.Trim().ToUpperInvariant() ?? string.Empty;

        if (!Supported.Contains(code))
            throw new DomainException($"Currency '{currency}' is not supported.");

        return code;
    }
}
