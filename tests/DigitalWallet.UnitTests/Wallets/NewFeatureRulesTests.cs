using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Requests;
using DigitalWallet.Domain.Scheduling;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.UnitTests.Wallets;

/// <summary>Rules for freeze, daily limit, payment requests and scheduled transfers.</summary>
public class NewFeatureRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    private static Wallet FundedWallet(decimal balance = 100m, string currency = "EUR")
    {
        var wallet = Wallet.Open(Guid.NewGuid(), currency, Now);

        // Credit(0) is rightly rejected by MoneyRules, so an empty wallet gets no credit at all.
        if (balance > 0)
            wallet.Credit(balance, Guid.NewGuid(), Now);

        return wallet;
    }

    // ---------------- Freeze ----------------

    [Fact]
    public void FrozenWallet_CannotSend_ButCanReceive()
    {
        var wallet = FundedWallet();
        wallet.Freeze();

        Assert.Throws<WalletFrozenException>(() => wallet.Debit(10m, Guid.NewGuid(), Now));
        wallet.Credit(5m, Guid.NewGuid(), Now); // incoming money is still fine
        Assert.Equal(105m, wallet.Balance);
    }

    [Fact]
    public void Unfreeze_AllowsSendingAgain()
    {
        var wallet = FundedWallet();
        wallet.Freeze();
        wallet.Unfreeze();

        wallet.Debit(10m, Guid.NewGuid(), Now);

        Assert.Equal(90m, wallet.Balance);
    }

    // ---------------- Daily limit ----------------

    [Fact]
    public void DailyLimit_AllowsUpToTheLimit_AndRejectsAboveIt()
    {
        var wallet = FundedWallet();
        wallet.SetDailyLimit(50m);

        wallet.EnsureWithinDailyLimit(sentToday: 30m, amount: 20m); // exactly 50: OK
        Assert.Throws<DailyLimitExceededException>(() => wallet.EnsureWithinDailyLimit(30m, 20.01m));
    }

    [Fact]
    public void NoDailyLimit_AllowsAnything()
    {
        var wallet = FundedWallet();
        wallet.EnsureWithinDailyLimit(1_000_000m, 1_000_000m); // no exception
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void DailyLimit_MustBePositive(int limit)
    {
        Assert.ThrowsAny<DomainException>(() => FundedWallet().SetDailyLimit(limit));
    }

    // ---------------- Payment requests ----------------

    [Fact]
    public void PaymentRequest_StartsPending_AndCanBePaidOnlyOnce()
    {
        var wallet = FundedWallet();
        var request = PaymentRequest.Create(wallet, Guid.NewGuid(), 20m, " Dinner ", Now);

        Assert.Equal(PaymentRequestStatus.Pending, request.Status);
        Assert.Equal("EUR", request.Currency);
        Assert.Equal("Dinner", request.Note);

        request.MarkPaid(Guid.NewGuid(), Now);
        Assert.Equal(PaymentRequestStatus.Paid, request.Status);

        Assert.Throws<DomainException>(() => request.MarkPaid(Guid.NewGuid(), Now));
        Assert.Throws<DomainException>(() => request.Decline(Now));
    }

    [Fact]
    public void PaymentRequest_FromYourself_IsRejected()
    {
        var wallet = FundedWallet();
        Assert.Throws<DomainException>(() => PaymentRequest.Create(wallet, wallet.OwnerId, 20m, null, Now));
    }

    [Fact]
    public void CancelledRequest_CannotBePaid()
    {
        var request = PaymentRequest.Create(FundedWallet(), Guid.NewGuid(), 20m, null, Now);
        request.Cancel(Now);

        Assert.Throws<DomainException>(() => request.MarkPaid(Guid.NewGuid(), Now));
    }

    // ---------------- Scheduled transfers ----------------

    private static ScheduledTransfer NewSchedule(TransferFrequency frequency) =>
        ScheduledTransfer.Create(FundedWallet(), FundedWallet(0m), 10m, null, frequency, Now.Date, Now);

    [Fact]
    public void Monthly_CompleteRun_MovesToNextMonth()
    {
        var schedule = NewSchedule(TransferFrequency.Monthly);
        var slot = schedule.NextRunUtc;

        Assert.True(schedule.CompleteRun(slot, "Sent", Now));

        Assert.Equal(slot.AddMonths(1), schedule.NextRunUtc);
        Assert.Equal("Sent", schedule.LastResult);
    }

    [Fact]
    public void Weekly_CompleteRun_MovesOneWeek()
    {
        var schedule = NewSchedule(TransferFrequency.Weekly);
        var slot = schedule.NextRunUtc;

        schedule.CompleteRun(slot, "Sent", Now);

        Assert.Equal(slot.AddDays(7), schedule.NextRunUtc);
    }

    [Fact]
    public void CompleteRun_ForTheSameSlotTwice_OnlyAdvancesOnce()
    {
        var schedule = NewSchedule(TransferFrequency.Monthly);
        var slot = schedule.NextRunUtc;

        Assert.True(schedule.CompleteRun(slot, "Sent", Now));
        Assert.False(schedule.CompleteRun(slot, "Sent", Now)); // a duplicate run must not skip a month

        Assert.Equal(slot.AddMonths(1), schedule.NextRunUtc);
    }

    [Fact]
    public void IdempotencyKey_IsUniquePerRun()
    {
        var schedule = NewSchedule(TransferFrequency.Monthly);
        var first = schedule.NextRunUtc;

        Assert.NotEqual(schedule.IdempotencyKeyFor(first), schedule.IdempotencyKeyFor(first.AddMonths(1)));
        Assert.True(schedule.IdempotencyKeyFor(first).Length <= WalletTransaction.MaxIdempotencyKeyLength);
    }

    [Fact]
    public void Schedule_InThePast_IsRejected()
    {
        Assert.Throws<DomainException>(() => ScheduledTransfer.Create(
            FundedWallet(), FundedWallet(0m), 10m, null, TransferFrequency.Monthly, Now.AddDays(-2), Now));
    }

    [Fact]
    public void Schedule_DifferentCurrencies_IsRejected()
    {
        Assert.Throws<DomainException>(() => ScheduledTransfer.Create(
            FundedWallet(), FundedWallet(0m, "GBP"), 10m, null, TransferFrequency.Monthly, Now, Now));
    }
}
