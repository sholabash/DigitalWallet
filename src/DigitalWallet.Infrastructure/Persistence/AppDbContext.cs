using DigitalWallet.Domain.Admin;
using DigitalWallet.Domain.Requests;
using DigitalWallet.Domain.Scheduling;
using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence;

/// <summary>EF Core's view of the database: one DbSet per table.</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<WalletTransaction> Transactions => Set<WalletTransaction>();
    public DbSet<PaymentRequest> PaymentRequests => Set<PaymentRequest>();
    public DbSet<ScheduledTransfer> ScheduledTransfers => Set<ScheduledTransfer>();
    public DbSet<AdminAuditEntry> AdminAuditLog => Set<AdminAuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration class in this project (see Configurations/).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
