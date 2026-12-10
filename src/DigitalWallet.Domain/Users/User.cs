using System.Net.Mail;
using DigitalWallet.Domain.Common;

namespace DigitalWallet.Domain.Users;

/// <summary>
/// A registered customer. The password is never stored - only a one-way hash of it.
/// </summary>
public sealed class User
{
    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    private User() { } // for EF Core

    public static User Register(string email, string fullName, string passwordHash, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainException("Full name is required.");

        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new DomainException("A password hash is required.");

        return new User
        {
            Id = Guid.CreateVersion7(),
            Email = NormalizeEmail(email),
            FullName = fullName.Trim(),
            PasswordHash = passwordHash,
            CreatedAtUtc = nowUtc
        };
    }

    /// <summary>
    /// Emails are stored lower-case and trimmed, so "Ade@Mail.com " and "ade@mail.com"
    /// are the same account.
    /// </summary>
    public static string NormalizeEmail(string? email)
    {
        var value = email?.Trim().ToLowerInvariant() ?? string.Empty;

        // MailAddress also accepts "Name <a@b.com>", so we also require the parsed
        // address to equal the input exactly.
        if (!MailAddress.TryCreate(value, out var parsed) || parsed.Address != value)
            throw new DomainException("Email address is not valid.");

        return value;
    }
}
