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

    /// <summary>A frozen wallet can still RECEIVE money, but nothing can leave it.</summary>
    public bool IsFrozen { get; private set; }

    /// <summary>Max amount that may be SENT to other people per day (UTC). Null = no limit.</summary>
    public decimal? DailyLimit { get; private set; }

    /// <summary>
    /// Concurrency token. PostgreSQL changes it every time the row is updated.
    /// When two requests load the same wallet and both try to save, the second save
    /// sees a different version and fails - so a balance can never be overwritten
    /// with stale data ("optimistic concurrency").
    /// </summary>
    public uint Version { get; private set; }

    /// <summary>
    /// Ledger entries created on this object since it was loaded or opened.
    /// The full history lives in the database and is read through a repository.
    /// </summary>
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
        if (IsFrozen)
            throw new WalletFrozenException(Id);

        MoneyRules.EnsureValidAmount(amount);

        if (amount > Balance)
            throw new InsufficientFundsException(Id, Balance, amount);

        Balance -= amount;
        return Record(EntryType.Debit, amount, transactionId, nowUtc);
    }

    /// <summary>Instantly blocks all money leaving this wallet (e.g. phone stolen).</summary>
    public void Freeze() => IsFrozen = true;

    public void Unfreeze() => IsFrozen = false;

    /// <summary>Sets or removes (null) the daily sending limit.</summary>
    public void SetDailyLimit(decimal? limit)
    {
        if (limit is { } value)
            MoneyRules.EnsureValidAmount(value);

        DailyLimit = limit;
    }

    /// <summary>
    /// Throws if sending <paramref name="amount"/> would take today's total over the limit.
    /// The caller passes <paramref name="sentToday"/> (read from the ledger), which keeps this rule
    /// a pure, easily tested function. Two parallel transfers can't both slip under the limit:
    /// both update this wallet row, so the version check makes the second one retry with fresh totals.
    /// </summary>
    public void EnsureWithinDailyLimit(decimal sentToday, decimal amount)
    {
        if (DailyLimit is { } limit && sentToday + amount > limit)
            throw new DailyLimitExceededException(Id, limit, sentToday, amount);
    }

    private LedgerEntry Record(EntryType type, decimal amount, Guid transactionId, DateTime nowUtc)
    {
        var entry = new LedgerEntry(Id, transactionId, type, amount, Balance, nowUtc);
        _entries.Add(entry);
        return entry;
    }
}
