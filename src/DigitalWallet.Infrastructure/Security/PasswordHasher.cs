using DigitalWallet.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace DigitalWallet.Infrastructure.Security;

/// <summary>
/// Wraps ASP.NET Core Identity's PasswordHasher: PBKDF2 with a random salt and many
/// iterations, so stolen hashes are very slow to crack. Never write your own crypto.
/// </summary>
internal sealed class PasswordHasher : IPasswordHasher
{
    // The Identity hasher is generic over a user type it doesn't actually use; any object works.
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object NoUser = new();

    public string Hash(string password) => Hasher.HashPassword(NoUser, password);

    public bool Verify(string passwordHash, string password) =>
        Hasher.VerifyHashedPassword(NoUser, passwordHash, password) != PasswordVerificationResult.Failed;
}
