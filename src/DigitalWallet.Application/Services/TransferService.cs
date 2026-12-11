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
    public Task<TransactionResponse> TransferAsync(
        TransferRequest request, string idempotencyKey, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;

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

                var transaction = WalletTransaction.Transfer(
                    from, to, request.Amount, userId, idempotencyKey, time.GetUtcNow().UtcDateTime, request.Note);

                // One transaction row + two ledger entries (debit and credit), plus the two
                // updated balances, are all saved together by the unit of work.
                transactions.Add(transaction);
                transactions.AddEntries(from.Entries.Concat(to.Entries));
                return transaction;
            },
            cancellationToken);
    }
}
