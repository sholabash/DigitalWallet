namespace DigitalWallet.Application.DTOs;

// Responses are records: immutable, compact, and compared by value (handy in tests).
// We never return Domain entities directly, so internal fields (like PasswordHash)
// can never leak out of the API by accident.

public sealed record AuthToken(string AccessToken, DateTime ExpiresAtUtc);

public sealed record AuthResponse(Guid UserId, string Email, string FullName, string AccessToken, DateTime ExpiresAtUtc);

public sealed record WalletResponse(Guid Id, string Currency, decimal Balance, DateTime CreatedAtUtc);

public sealed record TransactionResponse(
    Guid Id, string Type, Guid? FromWalletId, Guid ToWalletId, decimal Amount, string Currency, DateTime CreatedAtUtc,
    string? Note = null,
    decimal? ExchangeRate = null, decimal? ToAmount = null, string? ToCurrency = null); // exchanges only

/// <summary>
/// One line of a wallet's history. <see cref="Type"/> is Credit/Debit (money in/out);
/// <see cref="TransactionType"/> says why (TopUp, Transfer, Exchange).
/// </summary>
public sealed record LedgerEntryResponse(
    Guid Id, Guid TransactionId, string Type, decimal Amount, decimal BalanceAfter, DateTime CreatedAtUtc,
    string TransactionType = "", string? Note = null);

/// <summary>What an exchange would give you right now, before you confirm it.</summary>
public sealed record ExchangeQuoteResponse(
    string FromCurrency, string ToCurrency, decimal Rate, decimal Amount, decimal ToAmount);

/// <summary>A downloadable file (the CSV statement).</summary>
public sealed record StatementFile(string FileName, byte[] Content);

/// <summary>Who you are about to pay: their wallet and a shortened name (e.g. "Bola O.").</summary>
public sealed record RecipientResponse(Guid WalletId, string DisplayName, string Currency);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
