using DigitalWallet.Domain.Admin;
using DigitalWallet.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DigitalWallet.Infrastructure.Persistence.Configurations;

internal sealed class AdminAuditEntryConfiguration : IEntityTypeConfiguration<AdminAuditEntry>
{
    public void Configure(EntityTypeBuilder<AdminAuditEntry> builder)
    {
        builder.ToTable("admin_audit_log");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasMaxLength(40).IsRequired();
        builder.Property(a => a.TargetType).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Reason).HasMaxLength(AdminAuditEntry.MaxReasonLength);

        builder.HasIndex(a => a.CreatedAtUtc);            // newest first
        builder.HasIndex(a => new { a.TargetType, a.TargetId }); // "what happened to this wallet?"

        builder.HasOne<User>().WithMany().HasForeignKey(a => a.AdminUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
