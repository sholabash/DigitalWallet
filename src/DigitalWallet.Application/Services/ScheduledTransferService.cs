using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Scheduling;

namespace DigitalWallet.Application.Services;

/// <summary>Recurring transfers: create, list, cancel - and run the ones that are due.</summary>
public sealed class ScheduledTransferService(
    IScheduledTransferRepository schedules,
    IWalletRepository wallets,
    IUnitOfWork unitOfWork,
    TransferService transfers,
    ICurrentUser currentUser,
    TimeProvider time)
{
    public const int MaxPerRun = 100;

    public async Task<ScheduledTransferResponse> CreateAsync(
        CreateScheduledTransferRequest request, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;

        var from = await wallets.GetByIdAsync(request.FromWalletId, cancellationToken);
        if (from is null || from.OwnerId != me)
            throw new NotFoundException("Wallet", request.FromWalletId);

        var to = await wallets.GetByIdAsync(request.ToWalletId, cancellationToken)
            ?? throw new NotFoundException("Wallet", request.ToWalletId);

        if (!Enum.TryParse<TransferFrequency>(request.Frequency, ignoreCase: true, out var frequency))
            throw new DomainException("Frequency must be Weekly or Monthly.");

        var now = time.GetUtcNow().UtcDateTime;
        var firstRun = (request.FirstRunDate ?? DateOnly.FromDateTime(now))
            .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); // runs at 00:00 UTC on that day

        var schedule = ScheduledTransfer.Create(from, to, request.Amount, request.Note, frequency, firstRun, now);
        schedules.Add(schedule);
        await unitOfWork.CommitAsync(cancellationToken);

        var created = (await ListAsync(cancellationToken)).First(s => s.Id == schedule.Id);
        return created;
    }

    public async Task<IReadOnlyList<ScheduledTransferResponse>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await schedules.ListForOwnerAsync(currentUser.UserId, cancellationToken);
        return rows.Select(r => new ScheduledTransferResponse(
            r.Schedule.Id, r.Schedule.FromWalletId, r.Schedule.ToWalletId, DisplayNames.Short(r.RecipientName),
            r.Schedule.Amount, r.Schedule.Currency, r.Schedule.Note, r.Schedule.Frequency.ToString(),
            r.Schedule.NextRunUtc, r.Schedule.IsActive, r.Schedule.LastRunUtc, r.Schedule.LastResult)).ToList();
    }

    public async Task CancelAsync(Guid scheduleId, CancellationToken cancellationToken)
    {
        var schedule = await schedules.GetByIdAsync(scheduleId, cancellationToken);
        if (schedule is null || schedule.OwnerUserId != currentUser.UserId)
            throw new NotFoundException("Scheduled transfer", scheduleId);

        schedule.Cancel();
        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Called by the background job every minute. For each due schedule:
    ///  1. Make the transfer with a key unique to THIS run (safe to repeat).
    ///  2. Record the result and move NextRunUtc forward (only once per run).
    /// A failed transfer (no money, frozen wallet, over the limit) is recorded and the
    /// schedule moves on to its next date - it never retries in a tight loop.
    /// </summary>
    /// <returns>How many transfers were sent.</returns>
    public async Task<int> RunDueAsync(DateTime nowUtc, CancellationToken cancellationToken)
    {
        var sent = 0;
        var dueIds = await schedules.GetDueIdsAsync(nowUtc, MaxPerRun, cancellationToken);

        foreach (var id in dueIds)
        {
            unitOfWork.Clear(); // each schedule starts with fresh data

            var schedule = await schedules.GetByIdAsync(id, cancellationToken);
            if (schedule is null || !schedule.IsActive || schedule.NextRunUtc > nowUtc)
                continue; // cancelled or already handled by another run

            var slot = schedule.NextRunUtc;
            var transfer = new TransferRequest
            {
                FromWalletId = schedule.FromWalletId,
                ToWalletId = schedule.ToWalletId,
                Amount = schedule.Amount,
                Note = schedule.Note ?? "Scheduled transfer"
            };

            string result;
            try
            {
                await transfers.TransferAsUserAsync(schedule.OwnerUserId, transfer, schedule.IdempotencyKeyFor(slot), cancellationToken);
                result = "Sent";
                sent++;
            }
            catch (Exception ex) when (ex is DomainException or NotFoundException or ConflictException)
            {
                result = "Failed: " + ex.Message;
            }

            // Step 2 in its own small save: reload, then advance only if this slot is still pending.
            unitOfWork.Clear();
            var fresh = await schedules.GetByIdAsync(id, cancellationToken);
            if (fresh is not null && fresh.CompleteRun(slot, result, time.GetUtcNow().UtcDateTime))
            {
                try
                {
                    await unitOfWork.CommitAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    // Another job instance advanced it first - fine, nothing to do.
                }
            }
        }

        return sent;
    }
}
