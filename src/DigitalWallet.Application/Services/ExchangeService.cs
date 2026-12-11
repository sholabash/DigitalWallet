using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Services;

/// <summary>Converting money between two of my own wallets (e.g. EUR -> NGN).</summary>
public sealed class ExchangeService(
    IWalletRepository wallets,
    ITransactionRepository transactions,
    IExchangeRateProvider rates,
    IdempotentExecutor executor,
    ICurrentUser currentUser,
    TimeProvider time)
{
    /// <summary>
    /// Preview: "100 EUR gives you 165,000.00 NGN". Nothing is saved.
    /// The UI calls this as you type, so the user sees the result before confirming.
    /// </summary>
    public ExchangeQuoteResponse Quote(string fromCurrency, string toCurrency, decimal amount)
    {
        var from = CurrencyCode.Normalize(fromCurrency);
        var to = CurrencyCode.Normalize(toCurrency);

        if (from == to)
            throw new DomainException("Choose two different currencies.");

        MoneyRules.EnsureValidAmount(amount);

        var rate = rates.GetRate(from, to);
        return new ExchangeQuoteResponse(from, to, rate, amount, WalletTransaction.ConvertAmount(amount, rate));
    }

    /// <summary>Does the exchange. Same safety as transfers: idempotent and retried on concurrent updates.</summary>
    public Task<TransactionResponse> ExchangeAsync(
        ExchangeRequest request, string idempotencyKey, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;

        return executor.ExecuteAsync(
            userId,
            idempotencyKey,
            isSameRequest: existing => existing.IsSameRequest(
                TransactionType.Exchange, request.FromWalletId, request.ToWalletId, request.Amount),
            operation: async () =>
            {
                var from = await GetOwnedWalletAsync(request.FromWalletId, userId, cancellationToken);
                var to = await GetOwnedWalletAsync(request.ToWalletId, userId, cancellationToken);

                // The rate is read on the server at the moment of the exchange - the client
                // never sends a rate, so it can't invent a better one.
                var rate = rates.GetRate(from.Currency, to.Currency);

                var transaction = WalletTransaction.Exchange(
                    from, to, request.Amount, rate, userId, idempotencyKey, time.GetUtcNow().UtcDateTime);

                transactions.Add(transaction);
                transactions.AddEntries(from.Entries.Concat(to.Entries));
                return transaction;
            },
            cancellationToken);
    }

    private async Task<Wallet> GetOwnedWalletAsync(Guid walletId, Guid userId, CancellationToken cancellationToken)
    {
        var wallet = await wallets.GetByIdAsync(walletId, cancellationToken);

        if (wallet is null || wallet.OwnerId != userId)
            throw new NotFoundException("Wallet", walletId);

        return wallet;
    }
}
