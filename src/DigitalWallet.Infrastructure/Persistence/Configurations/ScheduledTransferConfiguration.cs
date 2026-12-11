using DigitalWallet.Domain.Scheduling;
using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DigitalWallet.Infrastructure.Persistence.Configurations;

internal sealed class ScheduledTransferConfiguration : IEntityTypeConfiguration<ScheduledTransfer>
{
    public void Configure(EntityTypeBuilder<ScheduledTransfer> builder)
    {
        builder.ToTable("scheduled_transfers", table =>
            table.HasCheckConstraint("ck_scheduled_transfers_amount_positive", "\"Amount\" > 0"));

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Amount).HasPrecision(18, 2);
        builder.Property(s => s.Currency).HasMaxLength(3).IsRequired();
        builder.Property(s => s.Note).HasMaxLength(ScheduledTransfer.MaxNoteLength);
        builder.Property(s => s.LastResult).HasMaxLength(ScheduledTransfer.MaxResultLength);
        builder.Property(s => s.Frequency).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.Version).IsRowVersion();

        // The background job asks "which ACTIVE schedules are due?" every minute.
        // A partial index holds only active rows, so it stays small and fast.
        builder.HasIndex(s => s.NextRunUtc).HasFilter("\"IsActive\" = TRUE");
        builder.HasIndex(s => s.OwnerUserId);

        builder.HasOne<User>().WithMany().HasForeignKey(s => s.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Wallet>().WithMany().HasForeignKey(s => s.FromWalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Wallet>().WithMany().HasForeignKey(s => s.ToWalletId).OnDelete(DeleteBehavior.Restrict);
    }
}
