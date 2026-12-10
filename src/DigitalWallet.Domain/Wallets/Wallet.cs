using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

/// <summary>
/// A wallet holds money in one currency. The balance can only change through
/// Credit and Debit, and every change is recorded as a ledger entry.
/// </summary>
public sealed class Wallet
{
    private readonly List<LedgerEntry> _entries = [];

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal Balance { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<LedgerEntry> Entries => _entries.AsReadOnly();

    private Wallet() { } // for EF Core

    public static Wallet Open(Guid ownerId, string currency, DateTime nowUtc)
    {
        if (ownerId == Guid.Empty)
            throw new DomainException("A wallet must have an owner.");

        return new Wallet
        {
            Id = Guid.CreateVersion7(),
            OwnerId = ownerId,
            Currency = CurrencyCode.Normalize(currency),
            Balance = 0m,
            CreatedAtUtc = nowUtc
        };
    }

    public LedgerEntry Credit(decimal amount, Guid transactionId, DateTime nowUtc)
    {
        MoneyRules.EnsureValidAmount(amount);

        Balance += amount;
        return Record(EntryType.Credit, amount, transactionId, nowUtc);
    }

    public LedgerEntry Debit(decimal amount, Guid transactionId, DateTime nowUtc)
    {
        MoneyRules.EnsureValidAmount(amount);

        if (amount > Balance)
            throw new InsufficientFundsException(Id, Balance, amount);

        Balance -= amount;
        return Record(EntryType.Debit, amount, transactionId, nowUtc);
    }

    private LedgerEntry Record(EntryType type, decimal amount, Guid transactionId, DateTime nowUtc)
    {
        var entry = new LedgerEntry(Id, transactionId, type, amount, Balance, nowUtc);
        _entries.Add(entry);
        return entry;
    }
}
