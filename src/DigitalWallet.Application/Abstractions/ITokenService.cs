using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Users;

namespace DigitalWallet.Application.Abstractions;

/// <summary>Creates the access token (JWT) a user sends with every request.</summary>
public interface ITokenService
{
    AuthToken CreateToken(User user);
}
