namespace DigitalWallet.Domain.Wallets;

/// <summary>
/// One line in a wallet's history. Entries are never edited or deleted:
/// to fix a mistake you add a new, opposite entry (like a real bank).
/// </summary>
public sealed class LedgerEntry
{
    public Guid Id { get; private set; }
    public Guid WalletId { get; private set; }
    public Guid TransactionId { get; private set; }
    public EntryType Type { get; private set; }
    public decimal Amount { get; private set; }
    public decimal BalanceAfter { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private LedgerEntry() { } // for EF Core

    internal LedgerEntry(Guid walletId, Guid transactionId, EntryType type,
        decimal amount, decimal balanceAfter, DateTime createdAtUtc)
    {
        Id = Guid.CreateVersion7();
        WalletId = walletId;
        TransactionId = transactionId;
        Type = type;
        Amount = amount;
        BalanceAfter = balanceAfter;
        CreatedAtUtc = createdAtUtc;
    }
}
