using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DigitalWallet.Infrastructure.Persistence;

/// <summary>
/// Saves all pending changes in one database transaction and translates database
/// errors into Application exceptions, so the Application layer never sees EF or Npgsql types.
/// </summary>
internal sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            // SaveChanges wraps every INSERT/UPDATE in a single transaction automatically.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Must come first: it is a subclass of DbUpdateException.
            throw new ConcurrencyConflictException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DuplicateKeyException(ex);
        }
    }

    public void Clear() => db.ChangeTracker.Clear();
}
