using DigitalWallet.Domain.Requests;
using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DigitalWallet.Infrastructure.Persistence.Configurations;

internal sealed class PaymentRequestConfiguration : IEntityTypeConfiguration<PaymentRequest>
{
    public void Configure(EntityTypeBuilder<PaymentRequest> builder)
    {
        builder.ToTable("payment_requests", table =>
            table.HasCheckConstraint("ck_payment_requests_amount_positive", "\"Amount\" > 0"));

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Amount).HasPrecision(18, 2);
        builder.Property(r => r.Currency).HasMaxLength(3).IsRequired();
        builder.Property(r => r.Note).HasMaxLength(PaymentRequest.MaxNoteLength);

        // Stored as text ("Pending") rather than a number: easier to read in the database.
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);

        // xmin row version: two parallel "Pay" clicks -> the second gets a conflict and fails safely.
        builder.Property(r => r.Version).IsRowVersion();

        // "Requests for me" and "requests I made" both need fast look-ups.
        builder.HasIndex(r => new { r.PayerUserId, r.CreatedAtUtc });
        builder.HasIndex(r => new { r.RequesterUserId, r.CreatedAtUtc });

        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RequesterUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.PayerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Wallet>().WithMany().HasForeignKey(r => r.RequesterWalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WalletTransaction>().WithMany().HasForeignKey(r => r.TransactionId).OnDelete(DeleteBehavior.Restrict);
    }
}
