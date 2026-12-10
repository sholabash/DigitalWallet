using System.Text;

namespace DigitalWallet.Api.Security;

/// <summary>Settings from the "Jwt" section of configuration.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "DigitalWallet";
    public string Audience { get; set; } = "DigitalWallet.Clients";

    /// <summary>Secret used to sign tokens. NEVER commit it - use user-secrets or an environment variable.</summary>
    public string Key { get; set; } = string.Empty;

    public int ExpiryMinutes { get; set; } = 60;

    /// <summary>Fail fast at startup instead of failing on the first login.</summary>
    public void Validate()
    {
        // HMAC-SHA256 needs a key of at least 256 bits (32 bytes).
        if (Encoding.UTF8.GetByteCount(Key) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:Key is missing or shorter than 32 characters. For local development run: " +
                "dotnet user-secrets set \"Jwt:Key\" \"<a long random value>\" --project src/DigitalWallet.Api");
        }
    }
}
