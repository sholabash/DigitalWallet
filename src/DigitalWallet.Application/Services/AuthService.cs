using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Services;

/// <summary>Sign-up and log-in.</summary>
public sealed class AuthService(
    IUserRepository users,
    IWalletRepository wallets,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    TimeProvider time)
{
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = User.NormalizeEmail(request.Email);

        // Friendly early check. The unique index in the database is the real guarantee
        // (two sign-ups with the same email at the same moment are caught below).
        if (await users.EmailExistsAsync(email, cancellationToken))
            throw new ConflictException("An account with this email already exists.");

        var now = time.GetUtcNow().UtcDateTime;
        var user = User.Register(email, request.FullName, passwordHasher.Hash(request.Password), now);

        // Every new customer gets a first wallet straight away.
        var wallet = Wallet.Open(user.Id, request.Currency, now);

        users.Add(user);
        wallets.Add(wallet);

        try
        {
            await unitOfWork.CommitAsync(cancellationToken); // user + wallet saved together
        }
        catch (DuplicateKeyException ex)
        {
            throw new ConflictException("An account with this email already exists.", ex);
        }

        return ToAuthResponse(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        string email;
        try
        {
            email = User.NormalizeEmail(request.Email);
        }
        catch (DomainException)
        {
            throw new AuthenticationFailedException();
        }

        var user = await users.GetByEmailAsync(email, cancellationToken);

        // Same error for "no such email" and "wrong password", so an attacker
        // cannot use the login form to find out which emails have accounts.
        if (user is null || !passwordHasher.Verify(user.PasswordHash, request.Password))
            throw new AuthenticationFailedException();

        // Checked AFTER the password, so this message can't be used to find accounts.
        if (user.IsSuspended)
            throw new ForbiddenException("This account is suspended. Please contact support.");

        return ToAuthResponse(user);
    }

    private AuthResponse ToAuthResponse(User user)
    {
        var token = tokenService.CreateToken(user);
        return new AuthResponse(user.Id, user.Email, user.FullName, token.AccessToken, token.ExpiresAtUtc, user.Role.ToString());
    }
}
