using System.ComponentModel.DataAnnotations;

namespace DigitalWallet.Application.DTOs;

// [ApiController] checks these attributes automatically and returns 400 Bad Request
// before our code even runs. The Domain still re-checks the business rules.

public sealed class RegisterRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;

    /// <summary>Currency of the first wallet that is opened for the user.</summary>
    [StringLength(3, MinimumLength = 3)]
    public string Currency { get; init; } = "EUR";
}

public sealed class LoginRequest
{
    [Required]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;
}

public sealed class OpenWalletRequest
{
    [Required, StringLength(3, MinimumLength = 3)]
    public string Currency { get; init; } = string.Empty;
}

public sealed class TopUpRequest
{
    [Range(0.01, 1_000_000)]
    public decimal Amount { get; init; }
}

public sealed class TransferRequest
{
    [Required]
    public Guid FromWalletId { get; init; }

    [Required]
    public Guid ToWalletId { get; init; }

    [Range(0.01, 1_000_000)]
    public decimal Amount { get; init; }

    /// <summary>Optional message, e.g. "Rent for March". Shown in both wallets' history.</summary>
    [StringLength(140)]
    public string? Note { get; init; }
}

/// <summary>Convert money between two of my own wallets (e.g. EUR to NGN).</summary>
public sealed class ExchangeRequest
{
    [Required]
    public Guid FromWalletId { get; init; }

    [Required]
    public Guid ToWalletId { get; init; }

    /// <summary>Amount to take from the source wallet, in its currency.</summary>
    [Range(0.01, 1_000_000)]
    public decimal Amount { get; init; }
}

/// <summary>Set (or remove with null) a wallet's daily sending limit.</summary>
public sealed class SetDailyLimitRequest
{
    [Range(0.01, 1_000_000)]
    public decimal? DailyLimit { get; init; }
}

/// <summary>Ask someone (by email) to pay money into one of my wallets.</summary>
public sealed class CreatePaymentRequestRequest
{
    [Required, EmailAddress]
    public string PayerEmail { get; init; } = string.Empty;

    [Required]
    public Guid ToWalletId { get; init; }

    [Range(0.01, 1_000_000)]
    public decimal Amount { get; init; }

    [StringLength(140)]
    public string? Note { get; init; }
}

/// <summary>Pay an incoming request from one of my wallets.</summary>
public sealed class PayRequestRequest
{
    [Required]
    public Guid FromWalletId { get; init; }
}

public sealed class CreateScheduledTransferRequest
{
    [Required]
    public Guid FromWalletId { get; init; }

    [Required]
    public Guid ToWalletId { get; init; }

    [Range(0.01, 1_000_000)]
    public decimal Amount { get; init; }

    /// <summary>"Weekly" or "Monthly".</summary>
    [Required]
    public string Frequency { get; init; } = "Monthly";

    /// <summary>Date of the first payment (UTC). Empty = today.</summary>
    public DateOnly? FirstRunDate { get; init; }

    [StringLength(140)]
    public string? Note { get; init; }
}
