using DigitalWallet.Application.Abstractions;
using DigitalWallet.Domain.Users;

namespace DigitalWallet.Application.Services;

/// <summary>
/// How the FIRST admin gets created. There is deliberately no "make me admin" endpoint:
/// the operator lists emails in configuration (Admin:Emails, kept in user-secrets), and at
/// start-up any registered user with one of those emails is promoted.
/// Removing an email from the list does NOT demote anyone - that would be a surprising side effect.
/// </summary>
public sealed class AdminBootstrapper(IUserRepository users, IUnitOfWork unitOfWork)
{
    /// <returns>Emails of users that were promoted just now.</returns>
    public async Task<IReadOnlyList<string>> PromoteAsync(IEnumerable<string> configuredEmails, CancellationToken cancellationToken)
    {
        var emails = new HashSet<string>();
        foreach (var email in configuredEmails)
        {
            try { emails.Add(User.NormalizeEmail(email)); }
            catch (Domain.Common.DomainException) { /* skip a typo in config rather than crash */ }
        }

        if (emails.Count == 0)
            return [];

        var found = await users.GetByEmailsAsync(emails, cancellationToken);
        var promoted = new List<string>();

        foreach (var user in found.Where(u => !u.IsAdmin))
        {
            user.PromoteToAdmin();
            promoted.Add(user.Email);
        }

        if (promoted.Count > 0)
            await unitOfWork.CommitAsync(cancellationToken);

        return promoted;
    }
}
