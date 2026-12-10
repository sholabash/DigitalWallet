using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Services;

/// <summary>
/// Runs a money operation safely:
///  1. Idempotency  - the same request (same key) is executed at most once.
///  2. Concurrency  - if another request changed the wallet first, start again with fresh data.
/// </summary>
public sealed class IdempotentExecutor(ITransactionRepository transactions, IUnitOfWork unitOfWork)
{
    public const int MaxAttempts = 3;

    /// <param name="userId">The user sending the request (keys are unique per user).</param>
    /// <param name="idempotencyKey">Value of the Idempotency-Key header.</param>
    /// <param name="isSameRequest">Checks an earlier transaction with this key asks for the same thing.</param>
    /// <param name="operation">Loads the wallets, changes them, and registers the new rows. Runs again on retry.</param>
    public async Task<TransactionResponse> ExecuteAsync(
        Guid userId,
        string idempotencyKey,
        Func<WalletTransaction, bool> isSameRequest,
        Func<Task<WalletTransaction>> operation,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            // Already done? Return the original result instead of paying again.
            var existing = await transactions.GetByIdempotencyKeyAsync(userId, idempotencyKey, cancellationToken);
            if (existing is not null)
            {
                return isSameRequest(existing)
                    ? existing.ToResponse()
                    : throw new ConflictException("This Idempotency-Key was already used for a different request.");
            }

            try
            {
                var transaction = await operation();
                await unitOfWork.CommitAsync(cancellationToken);
                return transaction.ToResponse();
            }
            catch (ConcurrencyConflictException) when (attempt < MaxAttempts)
            {
                // Another request updated one of the wallets after we loaded it.
                // Throw away our stale copies and run the whole operation again.
                unitOfWork.Clear();
            }
            catch (DuplicateKeyException) when (attempt < MaxAttempts)
            {
                // The SAME key was saved by a parallel request a moment ago.
                // Loop round: the check at the top will now find it and return it.
                unitOfWork.Clear();
            }
        }
    }
}
