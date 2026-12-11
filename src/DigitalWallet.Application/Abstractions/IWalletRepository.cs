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

    /// <summary>Total SENT to other people (transfers out) since <paramref name="sinceUtc"/> - for the daily limit.</summary>
    Task<decimal> GetSentSinceAsync(Guid walletId, DateTime sinceUtc, CancellationToken cancellationToken);

    /// <summary>Money in / out per calendar month since <paramref name="sinceUtc"/> (SQL GROUP BY).</summary>
    Task<IReadOnlyList<MonthlyFlowResponse>> GetMonthlyFlowsAsync(Guid walletId, DateTime sinceUtc, CancellationToken cancellationToken);

    /// <summary>Ledger lines across all of a user's wallets, filtered and paged.</summary>
    Task<PagedResult<ActivityItemResponse>> GetActivityAsync(ActivityFilter filter, CancellationToken cancellationToken);

    /// <summary>The wallet in <paramref name="currency"/> owned by the user with this email, or null.</summary>
    Task<RecipientResponse?> FindRecipientAsync(string normalizedEmail, string currency, CancellationToken cancellationToken);

    /// <summary>A page of a wallet's history, newest first, with each entry's transaction type and note.</summary>
    Task<PagedResult<LedgerEntryResponse>> GetEntriesAsync(Guid walletId, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>All entries since <paramref name="sinceUtc"/> (newest first, at most <paramref name="maxRows"/>), for statements.</summary>
    Task<IReadOnlyList<LedgerEntryResponse>> GetEntriesSinceAsync(Guid walletId, DateTime sinceUtc, int maxRows, CancellationToken cancellationToken);
}
