using DigitalWallet.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DigitalWallet.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(u => u.Id);

        // Our code creates the IDs (Guid v7), so EF must not treat a set ID as "already saved".
        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.Property(u => u.Email).HasMaxLength(256).IsRequired();
        builder.Property(u => u.FullName).HasMaxLength(200).IsRequired();
        builder.Property(u => u.PasswordHash).IsRequired();

        // Stored as text ("Customer"/"Admin"). Existing rows get "Customer" when the migration runs.
        builder.Property(u => u.Role).HasConversion<string>().HasMaxLength(16)
            .HasDefaultValue(UserRole.Customer).HasSentinel(UserRole.Customer);

        // The database guarantees one account per email, even under parallel sign-ups.
        builder.HasIndex(u => u.Email).IsUnique();
    }
}
