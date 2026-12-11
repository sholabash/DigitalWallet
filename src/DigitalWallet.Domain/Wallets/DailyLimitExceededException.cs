using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

public sealed class DailyLimitExceededException(Guid walletId, decimal limit, decimal sentToday, decimal requested)
    : DomainException($"Daily limit of {limit:0.00} reached: {sentToday:0.00} already sent today, {requested:0.00} requested.")
{
    public Guid WalletId { get; } = walletId;
    public decimal Limit { get; } = limit;
}
