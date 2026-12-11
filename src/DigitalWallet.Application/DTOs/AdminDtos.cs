namespace DigitalWallet.Application.DTOs;

// Everything the admin area sends and receives. Admins see full names and emails
// (customers only ever see "Bola O.").

/// <summary>Totals for one currency: how much money the platform holds and how much moved.</summary>
public sealed record CurrencyTotalResponse(
    string Currency, int Wallets, decimal TotalBalance, decimal VolumeLast24h, decimal VolumeLast7d);

/// <summary>Number of transactions on one day, for the activity chart.</summary>
public sealed record DailyCountResponse(DateOnly Day, int TopUps, int Transfers, int Exchanges);

public sealed record AdminOverviewResponse(
    int TotalUsers,
    int NewUsersLast7d,
    int SuspendedUsers,
    int TotalWallets,
    int FrozenWallets,
    int TransactionsLast24h,
    int TransactionsLast7d,
    int PendingPaymentRequests,
    int ActiveSchedules,
    int FailedScheduleRuns,
    IReadOnlyList<CurrencyTotalResponse> Currencies,
    IReadOnlyList<DailyCountResponse> Last14Days);

public sealed record AdminUserResponse(
    Guid Id, string FullName, string Email, string Role, bool IsSuspended,
    int WalletCount, int TransactionCount, DateTime CreatedAtUtc);

public sealed record AdminWalletResponse(
    Guid Id, Guid OwnerId, string Currency, decimal Balance, bool IsFrozen, decimal? DailyLimit, DateTime CreatedAtUtc);

/// <summary>One transaction with BOTH sides named - the main monitoring view.</summary>
public sealed record AdminTransactionResponse(
    Guid Id, string Type, decimal Amount, string Currency,
    Guid? FromWalletId, string? FromName, string? FromEmail,
    Guid ToWalletId, string ToName, string ToEmail,
    string InitiatedByEmail, string? Note, decimal? ExchangeRate, decimal? ToAmount, string? ToCurrency,
    DateTime CreatedAtUtc);

public sealed record AdminUserDetailResponse(
    AdminUserResponse User,
    IReadOnlyList<AdminWalletResponse> Wallets,
    IReadOnlyList<AdminTransactionResponse> RecentTransactions);

public sealed record AuditEntryResponse(
    Guid Id, string AdminEmail, string Action, string TargetType, Guid TargetId, string? Reason, DateTime CreatedAtUtc);

/// <summary>A wallet whose stored balance doesn't match its ledger - should never happen.</summary>
public sealed record ReconciliationIssueResponse(Guid WalletId, string OwnerEmail, string Currency, decimal Balance, decimal LedgerBalance);

public sealed record ReconciliationResponse(int WalletsChecked, IReadOnlyList<ReconciliationIssueResponse> Issues, DateTime CheckedAtUtc);

/// <summary>Body for freeze / suspend actions. A reason is required: it goes in the audit log.</summary>
public sealed class AdminActionRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(300, MinimumLength = 3)]
    public string Reason { get; init; } = string.Empty;
}
