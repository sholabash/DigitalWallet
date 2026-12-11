using System.Security.Claims;
using System.Text;
using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Users;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DigitalWallet.Api.Security;

/// <summary>
/// Creates a signed JSON Web Token. The client sends it back in the
/// "Authorization: Bearer &lt;token&gt;" header; because it is signed with our secret key,
/// the API can trust the user ID inside it without a database lookup.
/// </summary>
public sealed class JwtTokenService(JwtOptions options, TimeProvider time) : ITokenService
{
    private readonly JsonWebTokenHandler _handler = new();

    public AuthToken CreateToken(User user)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(options.ExpiryMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,     // who created the token
            Audience = options.Audience, // who the token is for
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),    // the user ID
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(AuthPolicies.RoleClaim, user.Role.ToString()),          // "Customer" or "Admin"
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()) // unique token ID
            }),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key)),
                SecurityAlgorithms.HmacSha256)
        };

        return new AuthToken(_handler.CreateToken(descriptor), expires);
    }
}
