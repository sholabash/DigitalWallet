using System.Globalization;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.UnitTests.Wallets;

public class WalletTests
{
    // A fixed "now" makes every test repeatable, whatever time it runs.
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    private static Wallet NewWallet() => Wallet.Open(Guid.NewGuid(), "EUR", Now);

    // Attributes can't hold decimals, so test data is written as text.
    private static decimal Money(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    [Fact]
    public void Open_NewWallet_HasZeroBalanceAndNoEntries()
    {
        var wallet = NewWallet();

        Assert.Equal(0m, wallet.Balance);
        Assert.Empty(wallet.Entries);
        Assert.Equal("EUR", wallet.Currency);
    }

    [Fact]
    public void Open_LowercaseCurrency_IsNormalised()
    {
        var wallet = Wallet.Open(Guid.NewGuid(), " ngn ", Now);

        Assert.Equal("NGN", wallet.Currency);
    }

    [Theory]
    [InlineData("XYZ")]
    [InlineData("")]
    [InlineData("EURO")]
    public void Open_UnsupportedCurrency_Throws(string currency)
    {
        Assert.Throws<DomainException>(() => Wallet.Open(Guid.NewGuid(), currency, Now));
    }

    [Fact]
    public void Open_WithoutOwner_Throws()
    {
        Assert.Throws<DomainException>(() => Wallet.Open(Guid.Empty, "EUR", Now));
    }

    [Fact]
    public void Credit_IncreasesBalance_AndRecordsCreditEntry()
    {
        var wallet = NewWallet();
        var transactionId = Guid.NewGuid();

        var entry = wallet.Credit(100.50m, transactionId, Now);

        Assert.Equal(100.50m, wallet.Balance);
        Assert.Equal(EntryType.Credit, entry.Type);
        Assert.Equal(100.50m, entry.Amount);
        Assert.Equal(100.50m, entry.BalanceAfter);
        Assert.Equal(transactionId, entry.TransactionId);
        Assert.Single(wallet.Entries);
    }

    [Fact]
    public void Debit_DecreasesBalance_AndRecordsDebitEntry()
    {
        var wallet = NewWallet();
        wallet.Credit(100m, Guid.NewGuid(), Now);

        var entry = wallet.Debit(30.25m, Guid.NewGuid(), Now);

        Assert.Equal(69.75m, wallet.Balance);
        Assert.Equal(EntryType.Debit, entry.Type);
        Assert.Equal(69.75m, entry.BalanceAfter);
        Assert.Equal(2, wallet.Entries.Count);
    }

    [Fact]
    public void Debit_ExactBalance_LeavesZero()
    {
        var wallet = NewWallet();
        wallet.Credit(50m, Guid.NewGuid(), Now);

        wallet.Debit(50m, Guid.NewGuid(), Now);

        Assert.Equal(0m, wallet.Balance);
    }

    [Fact]
    public void Debit_MoreThanBalance_ThrowsAndChangesNothing()
    {
        var wallet = NewWallet();
        wallet.Credit(20m, Guid.NewGuid(), Now);

        var ex = Assert.Throws<InsufficientFundsException>(
            () => wallet.Debit(20.01m, Guid.NewGuid(), Now));

        Assert.Equal(20m, ex.Balance);
        Assert.Equal(20.01m, ex.Requested);
        Assert.Equal(20m, wallet.Balance);   // balance untouched
        Assert.Single(wallet.Entries);       // no debit entry written
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("10.001")]
    public void Credit_InvalidAmount_Throws(string amount)
    {
        var wallet = NewWallet();

        Assert.Throws<DomainException>(() => wallet.Credit(Money(amount), Guid.NewGuid(), Now));
        Assert.Equal(0m, wallet.Balance);
    }

    [Fact]
    public void Decimal_IsExact_WhereDoubleIsNot()
    {
        // Why money uses decimal: 0.1 + 0.2 is not 0.3 in double.
        Assert.NotEqual(0.3, 0.1 + 0.2);
        Assert.Equal(0.3m, 0.1m + 0.2m);
    }
}
