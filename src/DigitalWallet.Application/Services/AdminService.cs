using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Admin;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Services;

/// <summary>
/// Everything the admin area can do. Two kinds of work:
///  - Monitoring (read-only): overview, users, transactions, ledger check, audit log.
///  - Actions (change data): freeze a wallet, suspend a user. Every action writes an
///    audit entry IN THE SAME database transaction, so there's never an action without a record.
/// Access is limited to admins by the API's "Admin" policy, not here.
/// </summary>
public sealed class AdminService(
    IAdminRepository admin,
    IUserRepository users,
    IWalletRepository wallets,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider time)
{
    public const int MaxPageSize = 100;

    // ---------------- Monitoring ----------------

    public Task<AdminOverviewResponse> GetOverviewAsync(CancellationToken cancellationToken) =>
        admin.GetOverviewAsync(Now, cancellationToken);

    public Task<PagedResult<AdminUserResponse>> GetUsersAsync(string? search, int page, int pageSize, CancellationToken cancellationToken) =>
        admin.GetUsersAsync(Clean(search), Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize), cancellationToken);

    public async Task<AdminUserDetailResponse> GetUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await admin.GetUserAsync(userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        var userWallets = await admin.GetWalletsOfUserAsync(userId, cancellationToken);
        var recent = await admin.GetTransactionsAsync(
            new AdminTransactionFilter(null, null, null, null, null, null, userId, 1, 20), cancellationToken);

        return new AdminUserDetailResponse(user, userWallets, recent.Items);
    }

    public Task<PagedResult<AdminTransactionResponse>> GetTransactionsAsync(
        string? type, string? currency, DateOnly? from, DateOnly? to, decimal? minAmount, string? search,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        TransactionType? parsedType = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            parsedType = Enum.TryParse<TransactionType>(type, ignoreCase: true, out var t) && Enum.IsDefined(t)
                ? t
                : throw new DomainException("Type must be TopUp, Transfer or Exchange.");
        }

        var filter = new AdminTransactionFilter(
            parsedType,
            string.IsNullOrWhiteSpace(currency) ? null : currency.Trim().ToUpperInvariant(),
            from?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            to?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), // "to" is inclusive
            minAmount,
            Clean(search),
            null,
            Math.Max(page, 1),
            Math.Clamp(pageSize, 1, MaxPageSize));

        return admin.GetTransactionsAsync(filter, cancellationToken);
    }

    public Task<ReconciliationResponse> ReconcileAsync(CancellationToken cancellationToken) =>
        admin.ReconcileAsync(Now, cancellationToken);

    public Task<PagedResult<AuditEntryResponse>> GetAuditLogAsync(int page, int pageSize, CancellationToken cancellationToken) =>
        admin.GetAuditLogAsync(Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize), cancellationToken);

    // ---------------- Actions (audited) ----------------

    public async Task<AdminWalletResponse> SetWalletFrozenAsync(
        Guid walletId, bool frozen, string reason, CancellationToken cancellationToken)
    {
        var wallet = await wallets.GetByIdAsync(walletId, cancellationToken)
            ?? throw new NotFoundException("Wallet", walletId);

        if (frozen) wallet.Freeze();
        else wallet.Unfreeze();

        admin.AddAudit(AdminAuditEntry.Record(
            currentUser.UserId, frozen ? "FreezeWallet" : "UnfreezeWallet", "Wallet", walletId, reason, Now));

        await unitOfWork.CommitAsync(cancellationToken); // wallet change + audit entry together

        return new AdminWalletResponse(wallet.Id, wallet.OwnerId, wallet.Currency, wallet.Balance,
            wallet.IsFrozen, wallet.DailyLimit, wallet.CreatedAtUtc);
    }

    public async Task SetUserSuspendedAsync(Guid userId, bool suspended, string reason, CancellationToken cancellationToken)
    {
        if (userId == currentUser.UserId)
            throw new DomainException("You can't suspend or reactivate your own account.");

        var user = await users.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (suspended) user.Suspend();
        else user.Reactivate();

        admin.AddAudit(AdminAuditEntry.Record(
            currentUser.UserId, suspended ? "SuspendUser" : "ReactivateUser", "User", userId, reason, Now));

        await unitOfWork.CommitAsync(cancellationToken);
    }

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
