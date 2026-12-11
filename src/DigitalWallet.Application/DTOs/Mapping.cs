using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.DTOs;

/// <summary>Converts Domain objects into response DTOs (hand-written: simple and fast).</summary>
public static class Mapping
{
    public static WalletResponse ToResponse(this Wallet wallet) =>
        new(wallet.Id, wallet.Currency, wallet.Balance, wallet.CreatedAtUtc, wallet.IsFrozen, wallet.DailyLimit);

    public static TransactionResponse ToResponse(this WalletTransaction transaction) =>
        new(transaction.Id, transaction.Type.ToString(), transaction.FromWalletId, transaction.ToWalletId,
            transaction.Amount, transaction.Currency, transaction.CreatedAtUtc,
            transaction.Note, transaction.ExchangeRate, transaction.ToAmount, transaction.ToCurrency);

    public static LedgerEntryResponse ToResponse(this LedgerEntry entry) =>
        new(entry.Id, entry.TransactionId, entry.Type.ToString(), entry.Amount, entry.BalanceAfter, entry.CreatedAtUtc);
}
