using DigitalWallet.Application.Abstractions;
using DigitalWallet.Infrastructure.Exchange;
using DigitalWallet.Infrastructure.Persistence;
using DigitalWallet.Infrastructure.Persistence.Repositories;
using DigitalWallet.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DigitalWallet.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Plugs the real implementations into the Application's interfaces.
    /// This is the only place that knows "IWalletRepository means PostgreSQL".
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<IPaymentRequestRepository, PaymentRequestRepository>();
        services.AddScoped<IScheduledTransferRepository, ScheduledTransferRepository>();
        services.AddScoped<IAdminRepository, AdminRepository>();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IExchangeRateProvider, FixedExchangeRateProvider>();

        // The real clock. Tests can swap in a fake TimeProvider to control "now".
        services.AddSingleton(TimeProvider.System);

        return services;
    }
}
