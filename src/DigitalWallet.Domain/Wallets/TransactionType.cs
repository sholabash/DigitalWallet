namespace DigitalWallet.Domain.Wallets;

public enum TransactionType
{
    TopUp = 1,    // money added to a wallet from outside (e.g. a card payment)
    Transfer = 2, // money moved from one wallet to another, same currency
    Exchange = 3  // money converted between two of the SAME user's wallets (e.g. EUR -> NGN)
}
