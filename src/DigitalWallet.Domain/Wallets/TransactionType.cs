namespace DigitalWallet.Domain.Wallets;

public enum TransactionType
{
    TopUp = 1,    // money added to a wallet from outside (e.g. a card payment)
    Transfer = 2  // money moved from one wallet to another
}
