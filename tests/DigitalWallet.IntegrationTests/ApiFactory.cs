using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace DigitalWallet.IntegrationTests;

/// <summary>
/// Starts a throw-away PostgreSQL container (Docker must be running), then boots the
/// real API in memory pointing at it. Tests talk to the API with a normal HttpClient,
/// so they cover routing, validation, auth, EF Core and SQL - everything except the network.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder()
        .WithImage("postgres:17-alpine")
        .Build();

    public async Task InitializeAsync()
    {
        await _database.StartAsync();

        // Environment variables override appsettings.json. "__" means ":" (a nested setting).
        // They are read when the API starts, which happens on the first CreateClient() call.
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", _database.GetConnectionString());
        Environment.SetEnvironmentVariable("Jwt__Key", "integration-tests-only-signing-key-0123456789");
        Environment.SetEnvironmentVariable("Database__MigrateOnStartup", "true");
        Environment.SetEnvironmentVariable("RateLimiting__AuthPermitLimit", "1000");
        Environment.SetEnvironmentVariable("ScheduledTransfers__WorkerEnabled", "false");
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();      // stop the API first...
        await _database.DisposeAsync(); // ...then remove the database container
    }
}
