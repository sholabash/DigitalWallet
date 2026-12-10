using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

/// <summary>
/// One money movement (a top-up or a transfer). Its ledger entries point back to it
/// through TransactionId, so for a transfer you can always find BOTH sides:
/// the debit on the sender and the credit on the receiver (double-entry bookkeeping).
/// </summary>
public sealed class WalletTransaction
{
    public const int MaxIdempotencyKeyLength = 100;

    public Guid Id { get; private set; }
    public TransactionType Type { get; private set; }
    public Guid? FromWalletId { get; private set; } // null for a top-up
    public Guid ToWalletId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public Guid InitiatedByUserId { get; private set; }

    /// <summary>
    /// A unique value the client sends with each payment request. If the same request
    /// is sent twice (e.g. the network dropped and the app retried), the database
    /// already has a transaction with this key, so we return it instead of paying twice.
    /// </summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    private WalletTransaction() { } // for EF Core

    private WalletTransaction(TransactionType type, Guid? fromWalletId, Guid toWalletId,
        decimal amount, string currency, Guid initiatedByUserId, string idempotencyKey, DateTime nowUtc)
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
        string idempotencyKey, DateTime nowUtc)
    {
        if (from.Id == to.Id)
            throw new DomainException("You cannot transfer money to the same wallet.");

        if (from.Currency != to.Currency)
            throw new DomainException(
                $"Currency mismatch: {from.Currency} to {to.Currency}. Currency conversion is not supported.");

        var transaction = new WalletTransaction(TransactionType.Transfer, from.Id, to.Id,
            amount, from.Currency, initiatedByUserId, idempotencyKey, nowUtc);

        // Debit FIRST: if the sender is short of money this throws, and the
        // receiver is never credited. Both changes are saved together or not at all.
        from.Debit(amount, transaction.Id, nowUtc);
        to.Credit(amount, transaction.Id, nowUtc);

        return transaction;
    }

    /// <summary>
    /// True when a repeated request (same idempotency key) asks for exactly the same thing.
    /// Re-using a key for a DIFFERENT payment is a client bug, which we reject.
    /// </summary>
    public bool IsSameRequest(TransactionType type, Guid? fromWalletId, Guid toWalletId, decimal amount) =>
        Type == type && FromWalletId == fromWalletId && ToWalletId == toWalletId && Amount == amount;
}
