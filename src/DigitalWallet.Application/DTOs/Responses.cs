namespace DigitalWallet.Application.DTOs;

// Responses are records: immutable, compact, and compared by value (handy in tests).
// We never return Domain entities directly, so internal fields (like PasswordHash)
// can never leak out of the API by accident.

public sealed record AuthToken(string AccessToken, DateTime ExpiresAtUtc);

public sealed record AuthResponse(Guid UserId, string Email, string FullName, string AccessToken, DateTime ExpiresAtUtc);

public sealed record WalletResponse(Guid Id, string Currency, decimal Balance, DateTime CreatedAtUtc);

public sealed record TransactionResponse(
    Guid Id, string Type, Guid? FromWalletId, Guid ToWalletId, decimal Amount, string Currency, DateTime CreatedAtUtc);

public sealed record LedgerEntryResponse(
    Guid Id, Guid TransactionId, string Type, decimal Amount, decimal BalanceAfter, DateTime CreatedAtUtc);

/// <summary>Who you are about to pay: their wallet and a shortened name (e.g. "Bola O.").</summary>
public sealed record RecipientResponse(Guid WalletId, string DisplayName, string Currency);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
