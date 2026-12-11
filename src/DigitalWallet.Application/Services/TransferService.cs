using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Services;

/// <summary>Sending money from one of my wallets to any other wallet.</summary>
public sealed class TransferService(
    IWalletRepository wallets,
    ITransactionRepository transactions,
    IdempotentExecutor executor,
    ICurrentUser currentUser,
    TimeProvider time)
{
    /// <summary>Transfer for the logged-in user (called by the API).</summary>
    public Task<TransactionResponse> TransferAsync(
        TransferRequest request, string idempotencyKey, CancellationToken cancellationToken) =>
        TransferAsUserAsync(currentUser.UserId, request, idempotencyKey, cancellationToken);

    /// <summary>
    /// Transfer for a given user. Used by the API, the scheduled-transfer job (no HTTP request,
    /// so no "current user") and payment requests.
    /// </summary>
    /// <param name="afterTransfer">
    /// Optional extra step that runs INSIDE the same database transaction - e.g. marking a
    /// payment request as Paid. Either both are saved or neither is.
    /// </param>
    public Task<TransactionResponse> TransferAsUserAsync(
        Guid userId,
        TransferRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken,
        Func<WalletTransaction, Task>? afterTransfer = null)
    {
        return executor.ExecuteAsync(
            userId,
            idempotencyKey,
            isSameRequest: existing => existing.IsSameRequest(
                TransactionType.Transfer, request.FromWalletId, request.ToWalletId, request.Amount),
            operation: async () =>
            {
                // Loaded fresh on every attempt, so a retry always sees the latest balances.
                var from = await wallets.GetByIdAsync(request.FromWalletId, cancellationToken);
                if (from is null || from.OwnerId != userId)
                    throw new NotFoundException("Wallet", request.FromWalletId); // can only spend your own money

                var to = await wallets.GetByIdAsync(request.ToWalletId, cancellationToken)
                    ?? throw new NotFoundException("Wallet", request.ToWalletId);

                var now = time.GetUtcNow().UtcDateTime;

                // Daily limit: how much has already been sent today (since 00:00 UTC)?
                if (from.DailyLimit is not null)
                {
                    var sentToday = await wallets.GetSentSinceAsync(from.Id, now.Date, cancellationToken);
                    from.EnsureWithinDailyLimit(sentToday, request.Amount);
                }

                var transaction = WalletTransaction.Transfer(
                    from, to, request.Amount, userId, idempotencyKey, now, request.Note);

                // One transaction row + two ledger entries (debit and credit), plus the two
                // updated balances, are all saved together by the unit of work.
                transactions.Add(transaction);
                transactions.AddEntries(from.Entries.Concat(to.Entries));

                if (afterTransfer is not null)
                    await afterTransfer(transaction);

                return transaction;
            },
            cancellationToken);
    }
}
