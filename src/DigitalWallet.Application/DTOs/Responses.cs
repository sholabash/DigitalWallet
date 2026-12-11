namespace DigitalWallet.Application.DTOs;

// Responses are records: immutable, compact, and compared by value (handy in tests).
// We never return Domain entities directly, so internal fields (like PasswordHash)
// can never leak out of the API by accident.

public sealed record AuthToken(string AccessToken, DateTime ExpiresAtUtc);

public sealed record AuthResponse(Guid UserId, string Email, string FullName, string AccessToken, DateTime ExpiresAtUtc,
    string Role = "Customer"); // the web app shows the Admin menu only when Role is "Admin"

public sealed record WalletResponse(Guid Id, string Currency, decimal Balance, DateTime CreatedAtUtc,
    bool IsFrozen = false, decimal? DailyLimit = null);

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

/// <summary>Money in vs out for one calendar month.</summary>
public sealed record MonthlyFlowResponse(int Year, int Month, decimal MoneyIn, decimal MoneyOut);

/// <summary>Spending insights for one wallet: the last N months plus today's sending vs the limit.</summary>
public sealed record InsightsResponse(
    string Currency, IReadOnlyList<MonthlyFlowResponse> Months, decimal SentToday, decimal? DailyLimit);

/// <summary>One ledger line across ALL of a user's wallets (the Activity page).</summary>
public sealed record ActivityItemResponse(
    Guid EntryId, Guid WalletId, string Currency, Guid TransactionId, string Direction, string TransactionType,
    decimal Amount, decimal BalanceAfter, string? Note, DateTime CreatedAtUtc);

/// <summary>A payment request seen from the current user's side ("Incoming" = they ask me to pay).</summary>
public sealed record PaymentRequestResponse(
    Guid Id, string Direction, string CounterpartyName, decimal Amount, string Currency, string? Note,
    string Status, DateTime CreatedAtUtc, DateTime? RespondedAtUtc);

public sealed record ScheduledTransferResponse(
    Guid Id, Guid FromWalletId, Guid ToWalletId, string RecipientName, decimal Amount, string Currency, string? Note,
    string Frequency, DateTime NextRunUtc, bool IsActive, DateTime? LastRunUtc, string? LastResult);

/// <summary>A downloadable file (the CSV statement).</summary>
public sealed record StatementFile(string FileName, byte[] Content);

/// <summary>Who you are about to pay: their wallet and a shortened name (e.g. "Bola O.").</summary>
public sealed record RecipientResponse(Guid WalletId, string DisplayName, string Currency);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
