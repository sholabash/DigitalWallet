using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Abstractions;

public interface ITransactionRepository
{
    Task<WalletTransaction?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken cancellationToken);
    void Add(WalletTransaction transaction);
    void AddEntries(IEnumerable<LedgerEntry> entries);
}
