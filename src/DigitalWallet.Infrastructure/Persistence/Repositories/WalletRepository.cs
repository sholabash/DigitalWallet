using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence.Repositories;

internal sealed class WalletRepository(AppDbContext db) : IWalletRepository
{
    // Tracked (no AsNoTracking): EF remembers the loaded values, notices the balance
    // change, and writes an UPDATE on commit.
    public Task<Wallet?> GetByIdAsync(Guid walletId, CancellationToken cancellationToken) =>
        db.Wallets.SingleOrDefaultAsync(w => w.Id == walletId, cancellationToken);

    // Read-only queries use AsNoTracking: faster and uses less memory.
    public async Task<IReadOnlyList<Wallet>> GetByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Wallets.AsNoTracking()
            .Where(w => w.OwnerId == ownerId)
            .OrderBy(w => w.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<bool> OwnerHasCurrencyAsync(Guid ownerId, string currency, CancellationToken cancellationToken) =>
        db.Wallets.AnyAsync(w => w.OwnerId == ownerId && w.Currency == currency, cancellationToken);

    public void Add(Wallet wallet) => db.Wallets.Add(wallet);

    // LINQ "join" becomes one SQL query: SELECT ... FROM wallets JOIN users ON ... WHERE ...
    public Task<RecipientResponse?> FindRecipientAsync(
        string normalizedEmail, string currency, CancellationToken cancellationToken) =>
        (from wallet in db.Wallets.AsNoTracking()
         join user in db.Users.AsNoTracking() on wallet.OwnerId equals user.Id
         where user.Email == normalizedEmail && wallet.Currency == currency
         select new RecipientResponse(wallet.Id, user.FullName, wallet.Currency))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<LedgerEntryResponse>> GetEntriesAsync(
        Guid walletId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var total = await db.LedgerEntries.CountAsync(e => e.WalletId == walletId, cancellationToken);
        var items = await QueryEntriesAsync(walletId, null, (page - 1) * pageSize, pageSize, cancellationToken);

        return new PagedResult<LedgerEntryResponse>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<LedgerEntryResponse>> GetEntriesSinceAsync(
        Guid walletId, DateTime sinceUtc, int maxRows, CancellationToken cancellationToken) =>
        await QueryEntriesAsync(walletId, sinceUtc, 0, maxRows, cancellationToken);

    public async Task<decimal> GetSentSinceAsync(Guid walletId, DateTime sinceUtc, CancellationToken cancellationToken)
    {
        // Only money sent to someone counts (Transfer debits). Exchanging between your own
        // wallets is not "spending", so it doesn't use up the daily limit.
        var total = await (
                from entry in db.LedgerEntries
                join transaction in db.Transactions on entry.TransactionId equals transaction.Id
                where entry.WalletId == walletId
                      && entry.Type == EntryType.Debit
                      && transaction.Type == TransactionType.Transfer
                      && entry.CreatedAtUtc >= sinceUtc
                select (decimal?)entry.Amount)
            .SumAsync(cancellationToken);

        return total ?? 0m; // SUM of no rows is NULL in SQL
    }

    public async Task<IReadOnlyList<MonthlyFlowResponse>> GetMonthlyFlowsAsync(
        Guid walletId, DateTime sinceUtc, CancellationToken cancellationToken)
    {
        // Becomes: SELECT date_part('year',...), date_part('month',...), SUM(CASE ...), SUM(CASE ...)
        //          FROM ledger_entries WHERE ... GROUP BY year, month
        // The database does the adding up; only ~12 small rows come back.
        return await db.LedgerEntries.AsNoTracking()
            .Where(e => e.WalletId == walletId && e.CreatedAtUtc >= sinceUtc)
            .GroupBy(e => new { e.CreatedAtUtc.Year, e.CreatedAtUtc.Month })
            .Select(g => new MonthlyFlowResponse(
                g.Key.Year,
                g.Key.Month,
                g.Sum(e => e.Type == EntryType.Credit ? e.Amount : 0m),
                g.Sum(e => e.Type == EntryType.Debit ? e.Amount : 0m)))
            .ToListAsync(cancellationToken);
    }

    public async Task<PagedResult<ActivityItemResponse>> GetActivityAsync(ActivityFilter filter, CancellationToken cancellationToken)
    {
        // Start with ALL entries of ALL the user's wallets, then add one WHERE per filter used.
        // IQueryable builds the SQL step by step; nothing runs until CountAsync/ToListAsync.
        var query =
            from entry in db.LedgerEntries.AsNoTracking()
            join wallet in db.Wallets.AsNoTracking() on entry.WalletId equals wallet.Id
            join transaction in db.Transactions.AsNoTracking() on entry.TransactionId equals transaction.Id
            where wallet.OwnerId == filter.OwnerId
            select new { entry, wallet.Currency, TransactionType = transaction.Type, transaction.Note };

        if (filter.WalletId is { } walletId)
            query = query.Where(x => x.entry.WalletId == walletId);
        if (filter.TransactionType is { } type)
            query = query.Where(x => x.TransactionType == type);
        if (filter.Direction is { } direction)
            query = query.Where(x => x.entry.Type == direction);
        if (filter.FromUtc is { } from)
            query = query.Where(x => x.entry.CreatedAtUtc >= from);
        if (filter.ToUtc is { } to)
            query = query.Where(x => x.entry.CreatedAtUtc < to);
        if (filter.Search is { } search)
        {
            // ILIKE = case-insensitive LIKE. Escape % and _ so the user's text is matched literally.
            var pattern = "%" + search.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
            query = query.Where(x => x.Note != null && EF.Functions.ILike(x.Note, pattern, @"\"));
        }

        var total = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(x => x.entry.CreatedAtUtc).ThenByDescending(x => x.entry.Id)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(x => new ActivityItemResponse(
                x.entry.Id, x.entry.WalletId, x.Currency, x.entry.TransactionId,
                x.entry.Type == EntryType.Credit ? "In" : "Out",
                x.TransactionType.ToString(), x.entry.Amount, x.entry.BalanceAfter, x.Note, x.entry.CreatedAtUtc))
            .ToList();

        return new PagedResult<ActivityItemResponse>(items, filter.Page, filter.PageSize, total);
    }

    /// <summary>
    /// Ledger entries JOINED with their transaction, so each history line can say WHY the
    /// money moved (TopUp / Transfer / Exchange) and show the sender's note. One SQL query.
    /// </summary>
    private async Task<List<LedgerEntryResponse>> QueryEntriesAsync(
        Guid walletId, DateTime? sinceUtc, int skip, int take, CancellationToken cancellationToken)
    {
        var rows = await (
                from entry in db.LedgerEntries.AsNoTracking()
                join transaction in db.Transactions.AsNoTracking() on entry.TransactionId equals transaction.Id
                where entry.WalletId == walletId && (sinceUtc == null || entry.CreatedAtUtc >= sinceUtc)
                orderby entry.CreatedAtUtc descending, entry.Id descending // Guid v7 = stable tie-breaker
                select new
                {
                    entry.Id, entry.TransactionId, entry.Type, entry.Amount, entry.BalanceAfter, entry.CreatedAtUtc,
                    TransactionType = transaction.Type, transaction.Note
                })
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        // Enum -> text is done in memory, after the SQL query has run.
        return rows
            .Select(r => new LedgerEntryResponse(r.Id, r.TransactionId, r.Type.ToString(), r.Amount,
                r.BalanceAfter, r.CreatedAtUtc, r.TransactionType.ToString(), r.Note))
            .ToList();
    }
}
