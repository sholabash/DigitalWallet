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

    public async Task<PagedResult<LedgerEntry>> GetEntriesAsync(
        Guid walletId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.LedgerEntries.AsNoTracking().Where(e => e.WalletId == walletId);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(e => e.CreatedAtUtc)
            .ThenByDescending(e => e.Id) // Guid v7 is time-ordered: a stable tie-breaker
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<LedgerEntry>(items, page, pageSize, total);
    }
}
