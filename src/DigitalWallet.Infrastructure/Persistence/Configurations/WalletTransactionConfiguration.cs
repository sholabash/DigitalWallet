using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DigitalWallet.Infrastructure.Persistence.Configurations;

internal sealed class WalletTransactionConfiguration : IEntityTypeConfiguration<WalletTransaction>
{
    public void Configure(EntityTypeBuilder<WalletTransaction> builder)
    {
        builder.ToTable("transactions", table =>
            table.HasCheckConstraint("ck_transactions_amount_positive", "\"Amount\" > 0"));

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.Amount).HasPrecision(18, 2);
        builder.Property(t => t.Currency).HasMaxLength(3).IsRequired();
        builder.Property(t => t.IdempotencyKey)
            .HasMaxLength(WalletTransaction.MaxIdempotencyKeyLength)
            .IsRequired();

        builder.Property(t => t.Note).HasMaxLength(WalletTransaction.MaxNoteLength);

        // Exchange-only columns (NULL for top-ups and transfers).
        builder.Property(t => t.ExchangeRate).HasPrecision(18, 6); // rates need more decimals than money
        builder.Property(t => t.ToAmount).HasPrecision(18, 2);
        builder.Property(t => t.ToCurrency).HasMaxLength(3);

        // THE idempotency guarantee: the same user can never save the same key twice,
        // even if two identical requests arrive in the same millisecond.
        builder.HasIndex(t => new { t.InitiatedByUserId, t.IdempotencyKey }).IsUnique();

        builder.HasOne<Wallet>().WithMany().HasForeignKey(t => t.FromWalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Wallet>().WithMany().HasForeignKey(t => t.ToWalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.InitiatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
