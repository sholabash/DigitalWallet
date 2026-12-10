using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Abstractions;

public interface IWalletRepository
{
    /// <summary>Loads a wallet for changing it (it is tracked, so changes are saved on commit).</summary>
    Task<Wallet?> GetByIdAsync(Guid walletId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Wallet>> GetByOwnerAsync(Guid ownerId, CancellationToken cancellationToken);
    Task<bool> OwnerHasCurrencyAsync(Guid ownerId, string currency, CancellationToken cancellationToken);
    void Add(Wallet wallet);

    /// <summary>A page of a wallet's history, newest first.</summary>
    Task<PagedResult<LedgerEntry>> GetEntriesAsync(Guid walletId, int page, int pageSize, CancellationToken cancellationToken);
}
