using DigitalWallet.Domain.Admin;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Users;

namespace DigitalWallet.UnitTests.Users;

public class AdminRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);

    private static User NewUser() => User.Register("ade@example.com", "Ade Bello", "hash", Now);

    [Fact]
    public void NewUser_IsACustomer_AndActive()
    {
        var user = NewUser();

        Assert.Equal(UserRole.Customer, user.Role);
        Assert.False(user.IsAdmin);
        Assert.False(user.IsSuspended);
    }

    [Fact]
    public void Suspend_ThenReactivate()
    {
        var user = NewUser();

        user.Suspend();
        Assert.True(user.IsSuspended);

        user.Reactivate();
        Assert.False(user.IsSuspended);
    }

    [Fact]
    public void Admin_CannotBeSuspended()
    {
        var user = NewUser();
        user.PromoteToAdmin();

        Assert.Throws<DomainException>(user.Suspend);
    }

    [Fact]
    public void AuditEntry_TrimsTheReason_AndCapsItsLength()
    {
        var entry = AdminAuditEntry.Record(Guid.NewGuid(), "FreezeWallet", "Wallet", Guid.NewGuid(), "  " + new string('x', 400), Now);

        Assert.Equal(AdminAuditEntry.MaxReasonLength, entry.Reason!.Length);
        Assert.Equal(Now, entry.CreatedAtUtc);
    }
}
