using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Users;

namespace DigitalWallet.UnitTests.Users;

public class UserTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Register_NormalisesEmail()
    {
        var user = User.Register("  Ade.Bello@Example.COM ", "Ade Bello", "hash", Now);

        Assert.Equal("ade.bello@example.com", user.Email);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    [InlineData("Ade <ade@example.com>")]
    public void Register_InvalidEmail_Throws(string email)
    {
        Assert.Throws<DomainException>(() => User.Register(email, "Ade Bello", "hash", Now));
    }

    [Fact]
    public void Register_WithoutName_Throws()
    {
        Assert.Throws<DomainException>(() => User.Register("ade@example.com", " ", "hash", Now));
    }
}
