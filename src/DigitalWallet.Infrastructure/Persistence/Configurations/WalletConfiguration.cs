using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DigitalWallet.Infrastructure.Persistence.Configurations;

internal sealed class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        // Last line of defence: even if code had a bug, PostgreSQL refuses a negative balance.
        builder.ToTable("wallets", table =>
            table.HasCheckConstraint("ck_wallets_balance_non_negative", "\"Balance\" >= 0"));

        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();

        builder.Property(w => w.Currency).HasMaxLength(3).IsRequired();

        // numeric(18,2): exact decimal storage, 2 decimal places, like the Domain rule.
        builder.Property(w => w.Balance).HasPrecision(18, 2);
        builder.Property(w => w.DailyLimit).HasPrecision(18, 2); // NULL = no limit

        // A uint row version is mapped by Npgsql to PostgreSQL's hidden "xmin" column,
        // which changes on every update. EF adds "WHERE xmin = <old value>" to each
        // UPDATE; if another request saved first, 0 rows match and EF throws
        // DbUpdateConcurrencyException (we turn that into a retry).
        builder.Property(w => w.Version).IsRowVersion();

        // At most one wallet per currency per user.
        builder.HasIndex(w => new { w.OwnerId, w.Currency }).IsUnique();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(w => w.OwnerId)
            .OnDelete(DeleteBehavior.Restrict); // never delete money history by accident

        // Entries are saved through ITransactionRepository.AddEntries, not through the wallet.
        builder.Ignore(w => w.Entries);
    }
}
