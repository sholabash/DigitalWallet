using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

/// <summary>
/// One money movement (a top-up, a transfer or a currency exchange). Its ledger entries
/// point back to it through TransactionId, so you can always find BOTH sides:
/// the debit on one wallet and the credit on the other (double-entry bookkeeping).
/// </summary>
public sealed class WalletTransaction
{
    public const int MaxIdempotencyKeyLength = 100;
    public const int MaxNoteLength = 140;

    public Guid Id { get; private set; }
    public TransactionType Type { get; private set; }
    public Guid? FromWalletId { get; private set; } // null for a top-up
    public Guid ToWalletId { get; private set; }

    /// <summary>Amount taken from the source (or added, for a top-up), in <see cref="Currency"/>.</summary>
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;

    public Guid InitiatedByUserId { get; private set; }

    /// <summary>
    /// A unique value the client sends with each payment request. If the same request
    /// is sent twice (e.g. the network dropped and the app retried), the database
    /// already has a transaction with this key, so we return it instead of paying twice.
    /// </summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    /// <summary>Optional message from the sender, e.g. "Rent for March".</summary>
    public string? Note { get; private set; }

    // ----- Only for currency exchanges (null otherwise) -----

    /// <summary>Units of <see cref="ToCurrency"/> for 1 unit of <see cref="Currency"/>.</summary>
    public decimal? ExchangeRate { get; private set; }

    /// <summary>Amount added to the destination wallet, in <see cref="ToCurrency"/>.</summary>
    public decimal? ToAmount { get; private set; }

    public string? ToCurrency { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private WalletTransaction() { } // for EF Core

    private WalletTransaction(TransactionType type, Guid? fromWalletId, Guid toWalletId, decimal amount,
        string currency, Guid initiatedByUserId, string idempotencyKey, DateTime nowUtc, string? note = null)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > MaxIdempotencyKeyLength)
            throw new DomainException($"Idempotency key is required and must be at most {MaxIdempotencyKeyLength} characters.");

        Id = Guid.CreateVersion7();
        Type = type;
        FromWalletId = fromWalletId;
        ToWalletId = toWalletId;
        Amount = amount;
        Currency = currency;
        InitiatedByUserId = initiatedByUserId;
        IdempotencyKey = idempotencyKey;
        Note = NormalizeNote(note);
        CreatedAtUtc = nowUtc;
    }

    /// <summary>Adds money to a wallet.</summary>
    /// <remarks>
    /// A production system would also debit a "settlement" account for the card
    /// payment so every transaction balances to zero; we keep top-ups simple here.
    /// </remarks>
    public static WalletTransaction TopUp(Wallet wallet, decimal amount, Guid initiatedByUserId,
        string idempotencyKey, DateTime nowUtc)
    {
        var transaction = new WalletTransaction(TransactionType.TopUp, null, wallet.Id,
            amount, wallet.Currency, initiatedByUserId, idempotencyKey, nowUtc);

        wallet.Credit(amount, transaction.Id, nowUtc);
        return transaction;
    }

    /// <summary>Moves money between two wallets: a debit on one and a credit on the other.</summary>
    public static WalletTransaction Transfer(Wallet from, Wallet to, decimal amount, Guid initiatedByUserId,
        string idempotencyKey, DateTime nowUtc, string? note = null)
    {
        if (from.Id == to.Id)
            throw new DomainException("You cannot transfer money to the same wallet.");

        if (from.Currency != to.Currency)
            throw new DomainException(
                $"Currency mismatch: {from.Currency} to {to.Currency}. Use a currency exchange instead.");

        var transaction = new WalletTransaction(TransactionType.Transfer, from.Id, to.Id,
            amount, from.Currency, initiatedByUserId, idempotencyKey, nowUtc, note);

        // Debit FIRST: if the sender is short of money this throws, and the
        // receiver is never credited. Both changes are saved together or not at all.
        from.Debit(amount, transaction.Id, nowUtc);
        to.Credit(amount, transaction.Id, nowUtc);

        return transaction;
    }

    /// <summary>
    /// Converts money between two wallets of the SAME owner, e.g. 100 EUR -> 165,000 NGN.
    /// The source is debited <paramref name="amount"/>; the destination is credited the
    /// converted amount. Both entries share this transaction's ID.
    /// </summary>
    public static WalletTransaction Exchange(Wallet from, Wallet to, decimal amount, decimal rate,
        Guid initiatedByUserId, string idempotencyKey, DateTime nowUtc)
    {
        if (from.Id == to.Id)
            throw new DomainException("Choose two different wallets.");

        if (from.OwnerId != to.OwnerId)
            throw new DomainException("You can only exchange between your own wallets.");

        if (from.Currency == to.Currency)
            throw new DomainException("Both wallets use the same currency. Use a transfer instead.");

        if (rate <= 0)
            throw new DomainException("The exchange rate must be greater than zero.");

        MoneyRules.EnsureValidAmount(amount);
        var toAmount = ConvertAmount(amount, rate);

        var transaction = new WalletTransaction(TransactionType.Exchange, from.Id, to.Id,
            amount, from.Currency, initiatedByUserId, idempotencyKey, nowUtc)
        {
            ExchangeRate = rate,
            ToAmount = toAmount,
            ToCurrency = to.Currency
        };

        from.Debit(amount, transaction.Id, nowUtc);   // throws first if funds are short
        to.Credit(toAmount, transaction.Id, nowUtc);

        return transaction;
    }

    /// <summary>
    /// amount x rate, rounded to whole cents with "banker's rounding" (MidpointRounding.ToEven):
    /// exact halves go to the nearest EVEN cent, so over millions of conversions the rounding
    /// doesn't drift in one direction. This is the standard in financial systems.
    /// </summary>
    public static decimal ConvertAmount(decimal amount, decimal rate)
    {
        var converted = Math.Round(amount * rate, MoneyRules.MaxDecimalPlaces, MidpointRounding.ToEven);

        if (converted <= 0)
            throw new DomainException("This amount is too small to exchange.");

        return converted;
    }

    /// <summary>
    /// True when a repeated request (same idempotency key) asks for exactly the same thing.
    /// Re-using a key for a DIFFERENT payment is a client bug, which we reject.
    /// </summary>
    public bool IsSameRequest(TransactionType type, Guid? fromWalletId, Guid toWalletId, decimal amount) =>
        Type == type && FromWalletId == fromWalletId && ToWalletId == toWalletId && Amount == amount;

    /// <summary>Trims the note; empty becomes null; too long is rejected.</summary>
    private static string? NormalizeNote(string? note)
    {
        var value = note?.Trim();
        if (string.IsNullOrEmpty(value))
            return null;

        if (value.Length > MaxNoteLength)
            throw new DomainException($"The note can be at most {MaxNoteLength} characters.");

        return value;
    }
}
