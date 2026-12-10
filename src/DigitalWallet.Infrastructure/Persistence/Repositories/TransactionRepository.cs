using DigitalWallet.Application.Abstractions;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence.Repositories;

internal sealed class TransactionRepository(AppDbContext db) : ITransactionRepository
{
    public Task<WalletTransaction?> GetByIdempotencyKeyAsync(
        Guid userId, string idempotencyKey, CancellationToken cancellationToken) =>
        db.Transactions.AsNoTracking()
            .SingleOrDefaultAsync(t => t.InitiatedByUserId == userId && t.IdempotencyKey == idempotencyKey,
                cancellationToken);

    public void Add(WalletTransaction transaction) => db.Transactions.Add(transaction);

    // Explicit Add marks each entry as a NEW row to INSERT.
    public void AddEntries(IEnumerable<LedgerEntry> entries) => db.LedgerEntries.AddRange(entries);
}
