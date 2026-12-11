using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Admin;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Abstractions;

/// <summary>Filters for the admin transaction search. Null = not used.</summary>
public sealed record AdminTransactionFilter(
    TransactionType? Type,
    string? Currency,
    DateTime? FromUtc,
    DateTime? ToUtc,
    decimal? MinAmount,
    string? Search,     // matches either side's name or email, or the note
    Guid? UserId,       // only transactions touching this user's wallets
    int Page,
    int PageSize);

/// <summary>
/// Read-heavy queries across ALL users, for the admin area. Kept apart from the
/// customer repositories so no customer endpoint can accidentally use them.
/// </summary>
public interface IAdminRepository
{
    Task<AdminOverviewResponse> GetOverviewAsync(DateTime nowUtc, CancellationToken cancellationToken);

    Task<PagedResult<AdminUserResponse>> GetUsersAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<AdminUserResponse?> GetUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AdminWalletResponse>> GetWalletsOfUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<PagedResult<AdminTransactionResponse>> GetTransactionsAsync(AdminTransactionFilter filter, CancellationToken cancellationToken);

    Task<ReconciliationResponse> ReconcileAsync(DateTime nowUtc, CancellationToken cancellationToken);

    void AddAudit(AdminAuditEntry entry);

    Task<PagedResult<AuditEntryResponse>> GetAuditLogAsync(int page, int pageSize, CancellationToken cancellationToken);
}
