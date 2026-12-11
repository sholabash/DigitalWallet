using DigitalWallet.Application.Abstractions;
using DigitalWallet.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence.Repositories;

internal sealed class ScheduledTransferRepository(AppDbContext db) : IScheduledTransferRepository
{
    public void Add(ScheduledTransfer schedule) => db.ScheduledTransfers.Add(schedule);

    public Task<ScheduledTransfer?> GetByIdAsync(Guid scheduleId, CancellationToken cancellationToken) =>
        db.ScheduledTransfers.SingleOrDefaultAsync(s => s.Id == scheduleId, cancellationToken);

    public async Task<IReadOnlyList<ScheduledTransferRow>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var rows = await (
                from schedule in db.ScheduledTransfers.AsNoTracking()
                join wallet in db.Wallets.AsNoTracking() on schedule.ToWalletId equals wallet.Id
                join user in db.Users.AsNoTracking() on wallet.OwnerId equals user.Id
                where schedule.OwnerUserId == ownerId
                orderby schedule.IsActive descending, schedule.NextRunUtc
                select new { schedule, user.FullName })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new ScheduledTransferRow(r.schedule, r.FullName)).ToList();
    }

    public async Task<IReadOnlyList<Guid>> GetDueIdsAsync(DateTime nowUtc, int max, CancellationToken cancellationToken) =>
        await db.ScheduledTransfers.AsNoTracking()
            .Where(s => s.IsActive && s.NextRunUtc <= nowUtc)
            .OrderBy(s => s.NextRunUtc) // oldest first
            .Select(s => s.Id)
            .Take(max)
            .ToListAsync(cancellationToken);
}
