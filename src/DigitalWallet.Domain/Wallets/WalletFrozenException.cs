using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Wallets;

public sealed class WalletFrozenException(Guid walletId)
    : DomainException("This wallet is frozen. Unfreeze it to send money.")
{
    public Guid WalletId { get; } = walletId;
}
