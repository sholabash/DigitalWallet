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

    /// <summary>Customer (default) or Admin. Admins can see everyone's data in the admin area.</summary>
    public UserRole Role { get; private set; } = UserRole.Customer;

    /// <summary>A suspended user can't log in, and their existing token stops working.</summary>
    public bool IsSuspended { get; private set; }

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

    public bool IsAdmin => Role == UserRole.Admin;

    /// <summary>Only done at start-up from the "Admin:Emails" setting - there is no API for it.</summary>
    public void PromoteToAdmin() => Role = UserRole.Admin;

    public void Suspend()
    {
        // Safety net: an admin locking out another admin (or themselves) is never what you want.
        if (IsAdmin)
            throw new DomainException("Admin accounts cannot be suspended.");

        IsSuspended = true;
    }

    public void Reactivate() => IsSuspended = false;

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
