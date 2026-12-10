using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using Microsoft.IdentityModel.JsonWebTokens;

namespace DigitalWallet.Api.Security;

/// <summary>Reads the user ID from the validated JWT of the current HTTP request.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId
    {
        get
        {
            var value = accessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            return Guid.TryParse(value, out var id) ? id : throw new AuthenticationFailedException();
        }
    }
}
