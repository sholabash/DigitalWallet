using DigitalWallet.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DigitalWallet.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use-case services. "Scoped" = one instance per HTTP request.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IdempotentExecutor>();
        services.AddScoped<AuthService>();
        services.AddScoped<WalletService>();
        services.AddScoped<TransferService>();
        services.AddScoped<ExchangeService>();
        services.AddScoped<PaymentRequestService>();
        services.AddScoped<ScheduledTransferService>();
        services.AddScoped<AdminService>();
        services.AddScoped<AdminBootstrapper>();
        return services;
    }
}
