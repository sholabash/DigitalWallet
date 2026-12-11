using DigitalWallet.Domain.Users;

namespace DigitalWallet.Application.Abstractions;

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);
    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken);
    void Add(User user);

    /// <summary>Tracked: changes (suspend, promote) are saved on commit.</summary>
    Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Cheap check run on every authenticated request: is this account still allowed in?</summary>
    Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Tracked users with these (normalized) emails - used to promote admins at start-up.</summary>
    Task<IReadOnlyList<User>> GetByEmailsAsync(IReadOnlyCollection<string> normalizedEmails, CancellationToken cancellationToken);
}
