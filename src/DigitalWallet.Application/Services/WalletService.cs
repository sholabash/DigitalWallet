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

    // ------------------------------------------------------------------
    // Wallet controls: freeze and daily limit
    // ------------------------------------------------------------------

    public async Task<WalletResponse> SetFrozenAsync(Guid walletId, bool frozen, CancellationToken cancellationToken)
    {
        var wallet = await GetOwnedWalletAsync(walletId, cancellationToken);

        if (frozen) wallet.Freeze();
        else wallet.Unfreeze();

        await unitOfWork.CommitAsync(cancellationToken);
        return wallet.ToResponse();
    }

    public async Task<WalletResponse> SetDailyLimitAsync(Guid walletId, decimal? dailyLimit, CancellationToken cancellationToken)
    {
        var wallet = await GetOwnedWalletAsync(walletId, cancellationToken);
        wallet.SetDailyLimit(dailyLimit);
        await unitOfWork.CommitAsync(cancellationToken);
        return wallet.ToResponse();
    }

    // ------------------------------------------------------------------
    // Spending insights
    // ------------------------------------------------------------------

    /// <summary>Money in vs out for each of the last <paramref name="months"/> months (empty months included as 0).</summary>
    public async Task<InsightsResponse> GetInsightsAsync(Guid walletId, int months, CancellationToken cancellationToken)
    {
        var wallet = await GetOwnedWalletAsync(walletId, cancellationToken);

        months = Math.Clamp(months, 1, 12);
        var now = time.GetUtcNow().UtcDateTime;
        var firstMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-(months - 1));

        var flows = await wallets.GetMonthlyFlowsAsync(walletId, firstMonth, cancellationToken);

        // The database only returns months that HAVE activity; fill the gaps with zeros
        // so the chart always shows every month.
        var allMonths = Enumerable.Range(0, months)
            .Select(i => firstMonth.AddMonths(i))
            .Select(m => flows.FirstOrDefault(f => f.Year == m.Year && f.Month == m.Month)
                         ?? new MonthlyFlowResponse(m.Year, m.Month, 0m, 0m))
            .ToList();

        var sentToday = await wallets.GetSentSinceAsync(walletId, now.Date, cancellationToken);
        return new InsightsResponse(wallet.Currency, allMonths, sentToday, wallet.DailyLimit);
    }

    // ------------------------------------------------------------------
    // Activity: all my wallets, with filters
    // ------------------------------------------------------------------

    public Task<PagedResult<ActivityItemResponse>> GetActivityAsync(
        Guid? walletId, string? transactionType, string? direction, DateOnly? from, DateOnly? to, string? search,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        TransactionType? type = null;
        if (!string.IsNullOrWhiteSpace(transactionType))
        {
            type = Enum.TryParse<TransactionType>(transactionType, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
                ? parsed
                : throw new DomainException("Type must be TopUp, Transfer or Exchange.");
        }

        EntryType? entryType = direction?.ToLowerInvariant() switch
        {
            null or "" => null,
            "in" => EntryType.Credit,
            "out" => EntryType.Debit,
            _ => throw new DomainException("Direction must be In or Out.")
        };

        var filter = new ActivityFilter(
            currentUser.UserId,
            walletId,
            type,
            entryType,
            from?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            to?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), // "to" date is inclusive
            string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            Math.Max(page, 1),
            Math.Clamp(pageSize, 1, MaxPageSize));

        return wallets.GetActivityAsync(filter, cancellationToken);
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
