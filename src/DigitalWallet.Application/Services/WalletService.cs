using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Services;

/// <summary>Opening wallets, viewing them, their history, and top-ups.</summary>
public sealed class WalletService(
    IWalletRepository wallets,
    ITransactionRepository transactions,
    IUnitOfWork unitOfWork,
    IdempotentExecutor executor,
    ICurrentUser currentUser,
    TimeProvider time)
{
    public const int MaxPageSize = 100;

    public async Task<IReadOnlyList<WalletResponse>> GetMyWalletsAsync(CancellationToken cancellationToken)
    {
        var owned = await wallets.GetByOwnerAsync(currentUser.UserId, cancellationToken);
        return owned.Select(w => w.ToResponse()).ToList();
    }

    public async Task<WalletResponse> GetMyWalletAsync(Guid walletId, CancellationToken cancellationToken)
    {
        var wallet = await GetOwnedWalletAsync(walletId, cancellationToken);
        return wallet.ToResponse();
    }

    public async Task<WalletResponse> OpenWalletAsync(OpenWalletRequest request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var wallet = Wallet.Open(userId, request.Currency, time.GetUtcNow().UtcDateTime);

        // One wallet per currency per user (also enforced by a unique index).
        if (await wallets.OwnerHasCurrencyAsync(userId, wallet.Currency, cancellationToken))
            throw new ConflictException($"You already have a {wallet.Currency} wallet.");

        wallets.Add(wallet);
        await unitOfWork.CommitAsync(cancellationToken);
        return wallet.ToResponse();
    }

    public async Task<PagedResult<LedgerEntryResponse>> GetHistoryAsync(
        Guid walletId, int page, int pageSize, CancellationToken cancellationToken)
    {
        await GetOwnedWalletAsync(walletId, cancellationToken); // ownership check only

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize); // never let a client ask for a million rows

        return await wallets.GetEntriesAsync(walletId, page, pageSize, cancellationToken);
    }

    public const int MaxStatementRows = 10_000;

    /// <summary>A CSV statement of the last <paramref name="days"/> days, oldest first, ready to open in Excel.</summary>
    public async Task<StatementFile> GetStatementAsync(Guid walletId, int days, CancellationToken cancellationToken)
    {
        var wallet = await GetOwnedWalletAsync(walletId, cancellationToken);

        days = Math.Clamp(days, 1, 366);
        var now = time.GetUtcNow().UtcDateTime;
        var entries = await wallets.GetEntriesSinceAsync(walletId, now.AddDays(-days), MaxStatementRows, cancellationToken);

        var content = StatementCsv.Build(wallet.Currency, entries.Reverse()); // statements read oldest -> newest
        return new StatementFile($"statement-{wallet.Currency}-{now:yyyy-MM-dd}.csv", content);
    }

    public Task<TransactionResponse> TopUpAsync(
        Guid walletId, TopUpRequest request, string idempotencyKey, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;

        return executor.ExecuteAsync(
            userId,
            idempotencyKey,
            isSameRequest: existing => existing.IsSameRequest(TransactionType.TopUp, null, walletId, request.Amount),
            operation: async () =>
            {
                var wallet = await GetOwnedWalletAsync(walletId, cancellationToken);
                var transaction = WalletTransaction.TopUp(
                    wallet, request.Amount, userId, idempotencyKey, time.GetUtcNow().UtcDateTime);

                transactions.Add(transaction);
                transactions.AddEntries(wallet.Entries);
                return transaction;
            },
            cancellationToken);
    }

    /// <summary>
    /// Finds the wallet to pay, by the recipient's email and the currency being sent.
    /// Only a shortened name is returned ("Bola O."), so the lookup can't be used to
    /// harvest people's full names.
    /// </summary>
    public async Task<RecipientResponse> FindRecipientAsync(string email, string currency, CancellationToken cancellationToken)
    {
        string normalizedEmail;
        try
        {
            normalizedEmail = User.NormalizeEmail(email);
        }
        catch (DomainException)
        {
            throw new NotFoundException("Recipient", email);
        }

        var recipient = await wallets.FindRecipientAsync(normalizedEmail, CurrencyCode.Normalize(currency), cancellationToken)
            ?? throw new NotFoundException("Recipient", email);

        return recipient with { DisplayName = ShortName(recipient.DisplayName) };
    }

    /// <summary>"Bola Okafor" becomes "Bola O."</summary>
    private static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "Wallet owner",
            1 => parts[0],
            _ => $"{parts[0]} {parts[^1][0]}."
        };
    }

    /// <summary>
    /// Loads a wallet only if the current user owns it. For someone else's wallet we
    /// answer "not found" (not "forbidden") so we don't even reveal that it exists.
    /// </summary>
    private async Task<Wallet> GetOwnedWalletAsync(Guid walletId, CancellationToken cancellationToken)
    {
        var wallet = await wallets.GetByIdAsync(walletId, cancellationToken);

        if (wallet is null || wallet.OwnerId != currentUser.UserId)
            throw new NotFoundException("Wallet", walletId);

        return wallet;
    }
}
