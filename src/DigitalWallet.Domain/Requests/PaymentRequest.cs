using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Domain.Requests;

/// <summary>
/// "Bola asks Ade for €20." A small state machine: it starts Pending and can move ONCE
/// to Paid, Declined or Cancelled. Any other move is rejected, so a request can never be paid twice.
/// </summary>
public sealed class PaymentRequest
{
    public const int MaxNoteLength = 140;

    public Guid Id { get; private set; }
    public Guid RequesterUserId { get; private set; }
    public Guid RequesterWalletId { get; private set; } // where the money goes
    public Guid PayerUserId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string? Note { get; private set; }
    public PaymentRequestStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? RespondedAtUtc { get; private set; }

    /// <summary>The transfer that paid this request (set when Paid).</summary>
    public Guid? TransactionId { get; private set; }

    /// <summary>Concurrency token (PostgreSQL xmin): two "Pay" clicks at once can't both succeed.</summary>
    public uint Version { get; private set; }

    private PaymentRequest() { } // for EF Core

    public static PaymentRequest Create(Wallet requesterWallet, Guid payerUserId, decimal amount, string? note, DateTime nowUtc)
    {
        if (payerUserId == requesterWallet.OwnerId)
            throw new DomainException("You can't request money from yourself.");

        MoneyRules.EnsureValidAmount(amount);

        var trimmed = note?.Trim();
        if (trimmed?.Length > MaxNoteLength)
            throw new DomainException($"The note can be at most {MaxNoteLength} characters.");

        return new PaymentRequest
        {
            Id = Guid.CreateVersion7(),
            RequesterUserId = requesterWallet.OwnerId,
            RequesterWalletId = requesterWallet.Id,
            PayerUserId = payerUserId,
            Amount = amount,
            Currency = requesterWallet.Currency,
            Note = string.IsNullOrEmpty(trimmed) ? null : trimmed,
            Status = PaymentRequestStatus.Pending,
            CreatedAtUtc = nowUtc
        };
    }

    public void MarkPaid(Guid transactionId, DateTime nowUtc)
    {
        EnsurePending();
        Status = PaymentRequestStatus.Paid;
        TransactionId = transactionId;
        RespondedAtUtc = nowUtc;
    }

    public void Decline(DateTime nowUtc)
    {
        EnsurePending();
        Status = PaymentRequestStatus.Declined;
        RespondedAtUtc = nowUtc;
    }

    public void Cancel(DateTime nowUtc)
    {
        EnsurePending();
        Status = PaymentRequestStatus.Cancelled;
        RespondedAtUtc = nowUtc;
    }

    private void EnsurePending()
    {
        if (Status != PaymentRequestStatus.Pending)
            throw new DomainException($"This request is already {Status.ToString().ToLowerInvariant()}.");
    }
}
