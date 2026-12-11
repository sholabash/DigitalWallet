using DigitalWallet.Domain.Scheduling;

namespace DigitalWallet.Application.Abstractions;

/// <summary>A schedule plus the recipient's name.</summary>
public sealed record ScheduledTransferRow(ScheduledTransfer Schedule, string RecipientName);

public interface IScheduledTransferRepository
{
    void Add(ScheduledTransfer schedule);

    /// <summary>Tracked: changes are saved on commit.</summary>
    Task<ScheduledTransfer?> GetByIdAsync(Guid scheduleId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ScheduledTransferRow>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>IDs of active schedules whose next run is due (NextRunUtc &lt;= now).</summary>
    Task<IReadOnlyList<Guid>> GetDueIdsAsync(DateTime nowUtc, int max, CancellationToken cancellationToken);
}
