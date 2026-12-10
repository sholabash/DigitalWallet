using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.UnitTests.Wallets;

public class WalletTransactionTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.NewGuid();

    private static Wallet NewWallet(string currency = "EUR", decimal balance = 0m)
    {
        var wallet = Wallet.Open(Guid.NewGuid(), currency, Now);
        if (balance > 0)
            wallet.Credit(balance, Guid.NewGuid(), Now);
        return wallet;
    }

    [Fact]
    public void Transfer_MovesMoney_AndBothEntriesShareTheTransactionId()
    {
        var from = NewWallet(balance: 100m);
        var to = NewWallet();

        var transaction = WalletTransaction.Transfer(from, to, 40m, UserId, "key-1", Now);

        Assert.Equal(60m, from.Balance);
        Assert.Equal(40m, to.Balance);

        // Double-entry: one debit and one credit, linked by the same transaction.
        var debit = from.Entries.Last();
        var credit = Assert.Single(to.Entries);
        Assert.Equal(EntryType.Debit, debit.Type);
        Assert.Equal(EntryType.Credit, credit.Type);
        Assert.Equal(transaction.Id, debit.TransactionId);
        Assert.Equal(transaction.Id, credit.TransactionId);
        Assert.Equal(debit.Amount, credit.Amount);
    }

    [Fact]
    public void Transfer_InsufficientFunds_ChangesNeitherWallet()
    {
        var from = NewWallet(balance: 10m);
        var to = NewWallet();

        Assert.Throws<InsufficientFundsException>(
            () => WalletTransaction.Transfer(from, to, 10.01m, UserId, "key-1", Now));

        Assert.Equal(10m, from.Balance);
        Assert.Equal(0m, to.Balance);
        Assert.Empty(to.Entries);
    }

    [Fact]
    public void Transfer_ToSameWallet_Throws()
    {
        var wallet = NewWallet(balance: 50m);

        Assert.Throws<DomainException>(
            () => WalletTransaction.Transfer(wallet, wallet, 10m, UserId, "key-1", Now));
    }

    [Fact]
    public void Transfer_BetweenDifferentCurrencies_Throws()
    {
        var euros = NewWallet("EUR", 50m);
        var naira = NewWallet("NGN");

        Assert.Throws<DomainException>(
            () => WalletTransaction.Transfer(euros, naira, 10m, UserId, "key-1", Now));
    }

    [Fact]
    public void TopUp_CreditsWallet()
    {
        var wallet = NewWallet();

        var transaction = WalletTransaction.TopUp(wallet, 75m, UserId, "key-1", Now);

        Assert.Equal(75m, wallet.Balance);
        Assert.Equal(TransactionType.TopUp, transaction.Type);
        Assert.Null(transaction.FromWalletId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TopUp_WithoutIdempotencyKey_Throws(string key)
    {
        var wallet = NewWallet();

        Assert.Throws<DomainException>(() => WalletTransaction.TopUp(wallet, 10m, UserId, key, Now));
        Assert.Equal(0m, wallet.Balance);
    }

    [Fact]
    public void IsSameRequest_DetectsAReusedKeyForADifferentAmount()
    {
        var from = NewWallet(balance: 100m);
        var to = NewWallet();
        var transaction = WalletTransaction.Transfer(from, to, 40m, UserId, "key-1", Now);

        Assert.True(transaction.IsSameRequest(TransactionType.Transfer, from.Id, to.Id, 40m));
        Assert.False(transaction.IsSameRequest(TransactionType.Transfer, from.Id, to.Id, 41m));
    }
}
