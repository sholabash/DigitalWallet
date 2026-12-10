using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

/// <summary>Rules every money amount must follow.</summary>
public static class MoneyRules
{
    public const int MaxDecimalPlaces = 2;

    public static void EnsureValidAmount(decimal amount)
    {
        if (amount <= 0)
            throw new DomainException("Amount must be greater than zero.");

        // 10.005 would be rounded to 10.01 or 10.00 - money must be exact, so reject it.
        if (decimal.Round(amount, MaxDecimalPlaces) != amount)
            throw new DomainException($"Amount cannot have more than {MaxDecimalPlaces} decimal places.");
    }
}
