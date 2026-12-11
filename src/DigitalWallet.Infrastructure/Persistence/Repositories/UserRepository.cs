using DigitalWallet.Application.Abstractions;
using DigitalWallet.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);

    public void Add(User user) => db.Users.Add(user);

    public Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

    // SELECT EXISTS(... WHERE "Id" = @id AND NOT "IsSuspended") - uses the primary key, very fast.
    public Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Id == userId && !u.IsSuspended, cancellationToken);

    public async Task<IReadOnlyList<User>> GetByEmailsAsync(
        IReadOnlyCollection<string> normalizedEmails, CancellationToken cancellationToken) =>
        await db.Users.Where(u => normalizedEmails.Contains(u.Email)).ToListAsync(cancellationToken);
}
