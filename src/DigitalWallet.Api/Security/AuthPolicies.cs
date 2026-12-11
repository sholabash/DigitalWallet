namespace DigitalWallet.Api.Security;

/// <summary>Names of authorization policies, so a typo becomes a compile error.</summary>
public static class AuthPolicies
{
    /// <summary>The token must carry the claim role = "Admin".</summary>
    public const string Admin = "admin";

    public const string RoleClaim = "role";
}
