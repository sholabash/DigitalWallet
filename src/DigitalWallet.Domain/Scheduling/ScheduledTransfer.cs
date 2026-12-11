using System.Globalization;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Domain.Scheduling;

/// <summary>
/// "Send Bola €50 every month." A background job picks up schedules whose NextRunUtc has
/// passed, makes the transfer, then moves NextRunUtc forward.
/// </summary>
public sealed class ScheduledTransfer
{
    public const int MaxNoteLength = 140;
    public const int MaxResultLength = 200;

    public Guid Id { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public Guid FromWalletId { get; private set; }
    public Guid ToWalletId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string? Note { get; private set; }
    public TransferFrequency Frequency { get; private set; }
    public DateTime NextRunUtc { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime? LastRunUtc { get; private set; }

    /// <summary>"Sent" or "Failed: insufficient funds..." - shown to the user.</summary>
    public string? LastResult { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>Concurrency token: if two job runs touch the same schedule, only one wins.</summary>
    public uint Version { get; private set; }

    private ScheduledTransfer() { } // for EF Core

    public static ScheduledTransfer Create(Wallet from, Wallet to, decimal amount, string? note,
        TransferFrequency frequency, DateTime firstRunUtc, DateTime nowUtc)
    {
        if (from.Id == to.Id)
            throw new DomainException("You cannot schedule a transfer to the same wallet.");

        if (from.Currency != to.Currency)
            throw new DomainException("Both wallets must use the same currency.");

        if (!Enum.IsDefined(frequency))
            throw new DomainException("Frequency must be Weekly or Monthly.");

        if (firstRunUtc.Date < nowUtc.Date)
            throw new DomainException("The start date can't be in the past.");

        MoneyRules.EnsureValidAmount(amount);

        var trimmed = note?.Trim();
        if (trimmed?.Length > MaxNoteLength)
            throw new DomainException($"The note can be at most {MaxNoteLength} characters.");

        return new ScheduledTransfer
        {
            Id = Guid.CreateVersion7(),
            OwnerUserId = from.OwnerId,
            FromWalletId = from.Id,
            ToWalletId = to.Id,
            Amount = amount,
            Currency = from.Currency,
            Note = string.IsNullOrEmpty(trimmed) ? null : trimmed,
            Frequency = frequency,
            NextRunUtc = firstRunUtc,
            IsActive = true,
            CreatedAtUtc = nowUtc
        };
    }

    /// <summary>
    /// The Idempotency-Key for ONE run, e.g. "schedule-3f2a...-202701010000".
    /// If the job crashes after paying but before saving the next date, the retry uses the
    /// same key, so the API returns the earlier payment instead of paying twice.
    /// </summary>
    public string IdempotencyKeyFor(DateTime runUtc) =>
        $"schedule-{Id:N}-{runUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Records the result of the run planned for <paramref name="runUtc"/> and moves to the next date.
    /// Returns false (and changes nothing) if that run was already completed - so running twice can't skip a payment.
    /// </summary>
    public bool CompleteRun(DateTime runUtc, string result, DateTime nowUtc)
    {
        if (!IsActive || NextRunUtc != runUtc)
            return false;

        LastRunUtc = nowUtc;
        LastResult = result.Length > MaxResultLength ? result[..MaxResultLength] : result;
        NextRunUtc = Frequency == TransferFrequency.Weekly ? runUtc.AddDays(7) : runUtc.AddMonths(1);
        return true;
    }

    public void Cancel() => IsActive = false;
}
