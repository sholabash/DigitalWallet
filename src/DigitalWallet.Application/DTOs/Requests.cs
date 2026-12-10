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
}
