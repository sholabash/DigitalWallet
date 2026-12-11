using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Admin;
using DigitalWallet.Domain.Requests;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence.Repositories;

/// <summary>
/// Admin queries. Everything is read with AsNoTracking and, wherever possible, counted or
/// summed INSIDE PostgreSQL (COUNT / SUM / GROUP BY) so only small results travel to the API.
/// </summary>
internal sealed class AdminRepository(AppDbContext db) : IAdminRepository
{
    public async Task<AdminOverviewResponse> GetOverviewAsync(DateTime nowUtc, CancellationToken ct)
    {
        var since24h = nowUtc.AddHours(-24);
        var since7d = nowUtc.AddDays(-7);
        var firstDay = nowUtc.Date.AddDays(-13); // 14 days including today

        // Note: one DbContext runs ONE query at a time, so these awaits are sequential on purpose.
        var totalUsers = await db.Users.CountAsync(ct);
        var newUsers = await db.Users.CountAsync(u => u.CreatedAtUtc >= since7d, ct);
        var suspended = await db.Users.CountAsync(u => u.IsSuspended, ct);
        var totalWallets = await db.Wallets.CountAsync(ct);
        var frozen = await db.Wallets.CountAsync(w => w.IsFrozen, ct);
        var tx24h = await db.Transactions.CountAsync(t => t.CreatedAtUtc >= since24h, ct);
        var tx7d = await db.Transactions.CountAsync(t => t.CreatedAtUtc >= since7d, ct);
        var pendingRequests = await db.PaymentRequests.CountAsync(r => r.Status == PaymentRequestStatus.Pending, ct);
        var activeSchedules = await db.ScheduledTransfers.CountAsync(s => s.IsActive, ct);
        var failedSchedules = await db.ScheduledTransfers.CountAsync(
            s => s.IsActive && s.LastResult != null && s.LastResult.StartsWith("Failed"), ct);

        // Money held per currency: SELECT "Currency", COUNT(*), SUM("Balance") FROM wallets GROUP BY "Currency"
        var balances = await db.Wallets
            .GroupBy(w => w.Currency)
            .Select(g => new { Currency = g.Key, Count = g.Count(), Total = g.Sum(w => w.Balance) })
            .ToListAsync(ct);

        // Money moved per currency (by the currency it LEFT in) over the last 7 days, and 24h within that.
        var volumes = await db.Transactions
            .Where(t => t.CreatedAtUtc >= since7d)
            .GroupBy(t => t.Currency)
            .Select(g => new
            {
                Currency = g.Key,
                Last7d = g.Sum(t => t.Amount),
                Last24h = g.Sum(t => t.CreatedAtUtc >= since24h ? t.Amount : 0m)
            })
            .ToListAsync(ct);

        var currencies = balances
            .Select(b =>
            {
                var v = volumes.FirstOrDefault(x => x.Currency == b.Currency);
                return new CurrencyTotalResponse(b.Currency, b.Count, b.Total, v?.Last24h ?? 0m, v?.Last7d ?? 0m);
            })
            .OrderByDescending(c => c.Wallets)
            .ToList();

        // Transactions per day and type: GROUP BY date_trunc('day', ...), "Type"
        var perDay = await db.Transactions
            .Where(t => t.CreatedAtUtc >= firstDay)
            .GroupBy(t => new { t.CreatedAtUtc.Date, t.Type })
            .Select(g => new { g.Key.Date, g.Key.Type, Count = g.Count() })
            .ToListAsync(ct);

        int CountFor(DateTime day, TransactionType type) =>
            perDay.Where(x => x.Date == day && x.Type == type).Sum(x => x.Count);

        // Every day appears, even days with no transactions.
        var last14 = Enumerable.Range(0, 14)
            .Select(i => firstDay.AddDays(i))
            .Select(day => new DailyCountResponse(DateOnly.FromDateTime(day),
                CountFor(day, TransactionType.TopUp), CountFor(day, TransactionType.Transfer), CountFor(day, TransactionType.Exchange)))
            .ToList();

        return new AdminOverviewResponse(totalUsers, newUsers, suspended, totalWallets, frozen, tx24h, tx7d,
            pendingRequests, activeSchedules, failedSchedules, currencies, last14);
    }

    public async Task<PagedResult<AdminUserResponse>> GetUsersAsync(string? search, int page, int pageSize, CancellationToken ct)
    {
        var users = db.Users.AsNoTracking();
        if (search is not null)
        {
            var pattern = LikePattern(search);
            users = users.Where(u => EF.Functions.ILike(u.Email, pattern, @"\") || EF.Functions.ILike(u.FullName, pattern, @"\"));
        }

        var total = await users.CountAsync(ct);
        var items = await ReadUsersAsync(users.OrderByDescending(u => u.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize), ct);

        return new PagedResult<AdminUserResponse>(items, page, pageSize, total);
    }

    public async Task<AdminUserResponse?> GetUserAsync(Guid userId, CancellationToken ct) =>
        (await ReadUsersAsync(db.Users.AsNoTracking().Where(u => u.Id == userId), ct)).SingleOrDefault();

    public async Task<IReadOnlyList<AdminWalletResponse>> GetWalletsOfUserAsync(Guid userId, CancellationToken ct) =>
        await db.Wallets.AsNoTracking()
            .Where(w => w.OwnerId == userId)
            .OrderBy(w => w.CreatedAtUtc)
            .Select(w => new AdminWalletResponse(w.Id, w.OwnerId, w.Currency, w.Balance, w.IsFrozen, w.DailyLimit, w.CreatedAtUtc))
            .ToListAsync(ct);

    public async Task<PagedResult<AdminTransactionResponse>> GetTransactionsAsync(AdminTransactionFilter f, CancellationToken ct)
    {
        // Each transaction joined to: receiving wallet + owner, sending wallet + owner (LEFT JOIN,
        // because top-ups have no sender), and the user who started it. One SQL query.
        var query =
            from t in db.Transactions.AsNoTracking()
            join toWallet in db.Wallets on t.ToWalletId equals toWallet.Id
            join toUser in db.Users on toWallet.OwnerId equals toUser.Id
            join initiator in db.Users on t.InitiatedByUserId equals initiator.Id
            from fromWallet in db.Wallets.Where(w => w.Id == t.FromWalletId).DefaultIfEmpty()
            from fromUser in db.Users.Where(u => u.Id == fromWallet.OwnerId).DefaultIfEmpty()
            select new { t, toWallet, toUser, fromWallet, fromUser, InitiatorEmail = initiator.Email };

        if (f.Type is { } type) query = query.Where(x => x.t.Type == type);
        if (f.Currency is { } currency) query = query.Where(x => x.t.Currency == currency || x.t.ToCurrency == currency);
        if (f.FromUtc is { } from) query = query.Where(x => x.t.CreatedAtUtc >= from);
        if (f.ToUtc is { } to) query = query.Where(x => x.t.CreatedAtUtc < to);
        if (f.MinAmount is { } min) query = query.Where(x => x.t.Amount >= min);
        if (f.UserId is { } userId) query = query.Where(x => x.toUser.Id == userId || (x.fromUser != null && x.fromUser.Id == userId));
        if (f.Search is { } search)
        {
            var p = LikePattern(search);
            query = query.Where(x =>
                EF.Functions.ILike(x.toUser.Email, p, @"\") || EF.Functions.ILike(x.toUser.FullName, p, @"\") ||
                (x.fromUser != null && (EF.Functions.ILike(x.fromUser.Email, p, @"\") || EF.Functions.ILike(x.fromUser.FullName, p, @"\"))) ||
                (x.t.Note != null && EF.Functions.ILike(x.t.Note, p, @"\")));
        }

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(x => x.t.CreatedAtUtc).ThenByDescending(x => x.t.Id)
            .Skip((f.Page - 1) * f.PageSize)
            .Take(f.PageSize)
            .Select(x => new
            {
                x.t,
                FromName = x.fromUser != null ? x.fromUser.FullName : null,
                FromEmail = x.fromUser != null ? x.fromUser.Email : null,
                ToName = x.toUser.FullName,
                ToEmail = x.toUser.Email,
                x.InitiatorEmail
            })
            .ToListAsync(ct);

        // Enum -> text in memory, after SQL has run (same approach as the customer history).
        var items = rows.Select(x => new AdminTransactionResponse(
                x.t.Id, x.t.Type.ToString(), x.t.Amount, x.t.Currency,
                x.t.FromWalletId, x.FromName, x.FromEmail,
                x.t.ToWalletId, x.ToName, x.ToEmail,
                x.InitiatorEmail, x.t.Note, x.t.ExchangeRate, x.t.ToAmount, x.t.ToCurrency,
                x.t.CreatedAtUtc))
            .ToList();

        return new PagedResult<AdminTransactionResponse>(items, f.Page, f.PageSize, total);
    }

    public async Task<ReconciliationResponse> ReconcileAsync(DateTime nowUtc, CancellationToken ct)
    {
        // The ledger is the source of truth: credits minus debits must equal the stored balance.
        // PostgreSQL computes the sum for every wallet; only mismatches come back.
        var checkedCount = await db.Wallets.CountAsync(ct);

        var issues = await (
                from w in db.Wallets.AsNoTracking()
                join owner in db.Users on w.OwnerId equals owner.Id
                let ledger = db.LedgerEntries
                    .Where(e => e.WalletId == w.Id)
                    .Sum(e => e.Type == EntryType.Credit ? e.Amount : -e.Amount)
                where ledger != w.Balance
                select new ReconciliationIssueResponse(w.Id, owner.Email, w.Currency, w.Balance, ledger))
            .Take(200)
            .ToListAsync(ct);

        return new ReconciliationResponse(checkedCount, issues, nowUtc);
    }

    public void AddAudit(AdminAuditEntry entry) => db.AdminAuditLog.Add(entry);

    public async Task<PagedResult<AuditEntryResponse>> GetAuditLogAsync(int page, int pageSize, CancellationToken ct)
    {
        var total = await db.AdminAuditLog.CountAsync(ct);
        var items = await (
                from a in db.AdminAuditLog.AsNoTracking()
                join adminUser in db.Users on a.AdminUserId equals adminUser.Id
                orderby a.CreatedAtUtc descending
                select new AuditEntryResponse(a.Id, adminUser.Email, a.Action, a.TargetType, a.TargetId, a.Reason, a.CreatedAtUtc))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<AuditEntryResponse>(items, page, pageSize, total);
    }

    /// <summary>Same columns for the list and the detail page; the counts are SQL sub-queries.</summary>
    private async Task<List<AdminUserResponse>> ReadUsersAsync(IQueryable<Domain.Users.User> users, CancellationToken ct)
    {
        var rows = await users
            .Select(u => new
            {
                u.Id, u.FullName, u.Email, u.Role, u.IsSuspended, u.CreatedAtUtc,
                Wallets = db.Wallets.Count(w => w.OwnerId == u.Id),
                Transactions = db.Transactions.Count(t => t.InitiatedByUserId == u.Id)
            })
            .ToListAsync(ct);

        return rows.Select(r => new AdminUserResponse(
                r.Id, r.FullName, r.Email, r.Role.ToString(), r.IsSuspended, r.Wallets, r.Transactions, r.CreatedAtUtc))
            .ToList();
    }

    /// <summary>"%text%" with % and _ escaped, so the admin's text is matched literally.</summary>
    private static string LikePattern(string text) =>
        "%" + text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
}
