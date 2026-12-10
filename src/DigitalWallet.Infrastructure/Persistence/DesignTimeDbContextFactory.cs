using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DigitalWallet.Infrastructure.Persistence;

/// <summary>
/// Used ONLY by the "dotnet ef" command-line tool when creating migrations.
/// Without it, the tool would have to start the whole API (and need the JWT key etc.).
/// The connection string is only used to pick the PostgreSQL SQL dialect - no connection is opened.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=digitalwallet;Username=postgres;Password=postgres")
            .Options;

        return new AppDbContext(options);
    }
}
