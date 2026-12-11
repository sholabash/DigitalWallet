using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence.Repositories;

internal sealed class WalletRepository(AppDbContext db) : IWalletRepository
{
    // Tracked (no AsNoTracking): EF remembers the loaded values, notices the balance
    // change, and writes an UPDATE on commit.
    public Task<Wallet?> GetByIdAsync(Guid walletId, CancellationToken cancellationToken) =>
        db.Wallets.SingleOrDefaultAsync(w => w.Id == walletId, cancellationToken);

    // Read-only queries use AsNoTracking: faster and uses less memory.
    public async Task<IReadOnlyList<Wallet>> GetByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Wallets.AsNoTracking()
            .Where(w => w.OwnerId == ownerId)
            .OrderBy(w => w.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<bool> OwnerHasCurrencyAsync(Guid ownerId, string currency, CancellationToken cancellationToken) =>
        db.Wallets.AnyAsync(w => w.OwnerId == ownerId && w.Currency == currency, cancellationToken);

    public void Add(Wallet wallet) => db.Wallets.Add(wallet);

    // LINQ "join" becomes one SQL query: SELECT ... FROM wallets JOIN users ON ... WHERE ...
    public Task<RecipientResponse?> FindRecipientAsync(
        string normalizedEmail, string currency, CancellationToken cancellationToken) =>
        (from wallet in db.Wallets.AsNoTracking()
         join user in db.Users.AsNoTracking() on wallet.OwnerId equals user.Id
         where user.Email == normalizedEmail && wallet.Currency == currency
         select new RecipientResponse(wallet.Id, user.FullName, wallet.Currency))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<LedgerEntryResponse>> GetEntriesAsync(
        Guid walletId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var total = await db.LedgerEntries.CountAsync(e => e.WalletId == walletId, cancellationToken);
        var items = await QueryEntriesAsync(walletId, null, (page - 1) * pageSize, pageSize, cancellationToken);

        return new PagedResult<LedgerEntryResponse>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<LedgerEntryResponse>> GetEntriesSinceAsync(
        Guid walletId, DateTime sinceUtc, int maxRows, CancellationToken cancellationToken) =>
        await QueryEntriesAsync(walletId, sinceUtc, 0, maxRows, cancellationToken);

    /// <summary>
    /// Ledger entries JOINED with their transaction, so each history line can say WHY the
    /// money moved (TopUp / Transfer / Exchange) and show the sender's note. One SQL query.
    /// </summary>
    private async Task<List<LedgerEntryResponse>> QueryEntriesAsync(
        Guid walletId, DateTime? sinceUtc, int skip, int take, CancellationToken cancellationToken)
    {
        var rows = await (
                from entry in db.LedgerEntries.AsNoTracking()
                join transaction in db.Transactions.AsNoTracking() on entry.TransactionId equals transaction.Id
                where entry.WalletId == walletId && (sinceUtc == null || entry.CreatedAtUtc >= sinceUtc)
                orderby entry.CreatedAtUtc descending, entry.Id descending // Guid v7 = stable tie-breaker
                select new
                {
                    entry.Id, entry.TransactionId, entry.Type, entry.Amount, entry.BalanceAfter, entry.CreatedAtUtc,
                    TransactionType = transaction.Type, transaction.Note
                })
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        // Enum -> text is done in memory, after the SQL query has run.
        return rows
            .Select(r => new LedgerEntryResponse(r.Id, r.TransactionId, r.Type.ToString(), r.Amount,
                r.BalanceAfter, r.CreatedAtUtc, r.TransactionType.ToString(), r.Note))
            .ToList();
    }
}
