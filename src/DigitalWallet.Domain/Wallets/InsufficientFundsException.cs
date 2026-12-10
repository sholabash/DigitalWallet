using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

public sealed class InsufficientFundsException : DomainException
{
    public Guid WalletId { get; }
    public decimal Balance { get; }
    public decimal Requested { get; }

    public InsufficientFundsException(Guid walletId, decimal balance, decimal requested)
        : base($"Wallet {walletId} has insufficient funds: balance {balance}, requested {requested}.")
    {
        WalletId = walletId;
        Balance = balance;
        Requested = requested;
    }
}
