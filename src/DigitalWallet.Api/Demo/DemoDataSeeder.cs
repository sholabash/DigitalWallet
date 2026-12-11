using DigitalWallet.Application.Abstractions;
using DigitalWallet.Domain.Users;
using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Api.Demo;

/// <summary>
/// Two demo customers who already use the wallet, so a recruiter sees a living app:
/// EUR and NGN wallets, top-ups and transfers with notes spread over the last two months
/// (the Insights chart has bars), all through the real domain rules and double-entry ledger.
/// Runs at start-up when Demo:Enabled is true; does nothing if the demo users already exist.
/// Demo accounts are never admins - nobody can use them to suspend real users.
/// </summary>
public static class DemoDataSeeder
{
    public const string AdaEmail = "demo.ada@digitalwallet.app";
    public const string BolaEmail = "demo.bola@digitalwallet.app";

    public static async Task SeedAsync(IServiceProvider root, IConfiguration configuration, ILogger logger)
    {
        var password = configuration["Demo:Password"];
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        {
            logger.LogWarning("Demo:Enabled is true but Demo:Password is missing or shorter than 8 characters - no demo data created.");
            return;
        }

        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var users = sp.GetRequiredService<IUserRepository>();

        if (await users.GetByEmailAsync(AdaEmail, CancellationToken.None) is not null)
        {
            logger.LogInformation("Demo data already present.");
            return;
        }

        var wallets = sp.GetRequiredService<IWalletRepository>();
        var transactions = sp.GetRequiredService<ITransactionRepository>();
        var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
        var hasher = sp.GetRequiredService<IPasswordHasher>();
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var start = now.AddDays(-60);

        var ada = User.Register(AdaEmail, "Ada Okafor", hasher.Hash(password), start);
        var bola = User.Register(BolaEmail, "Bola Adeyemi", hasher.Hash(password), start);
        users.Add(ada);
        users.Add(bola);

        var adaEur = Wallet.Open(ada.Id, "EUR", start);
        var adaNgn = Wallet.Open(ada.Id, "NGN", start);
        var bolaEur = Wallet.Open(bola.Id, "EUR", start);
        var bolaNgn = Wallet.Open(bola.Id, "NGN", start);
        foreach (var w in new[] { adaEur, adaNgn, bolaEur, bolaNgn }) wallets.Add(w);

        // A short, believable history - oldest first, so every running balance is correct.
        var n = 0;
        string Key() => $"demo-seed-{++n}";

        transactions.Add(WalletTransaction.TopUp(adaEur, 800m, ada.Id, Key(), now.AddDays(-55)));
        transactions.Add(WalletTransaction.TopUp(adaNgn, 350_000m, ada.Id, Key(), now.AddDays(-54)));
        transactions.Add(WalletTransaction.TopUp(bolaEur, 300m, bola.Id, Key(), now.AddDays(-50)));
        transactions.Add(WalletTransaction.Transfer(adaEur, bolaEur, 120m, ada.Id, Key(), now.AddDays(-41), "Flight to Lagos - my half"));
        transactions.Add(WalletTransaction.Transfer(bolaEur, adaEur, 35.50m, bola.Id, Key(), now.AddDays(-33), "Dinner at Nok"));
        transactions.Add(WalletTransaction.TopUp(bolaNgn, 120_000m, bola.Id, Key(), now.AddDays(-25)));
        transactions.Add(WalletTransaction.Transfer(adaNgn, bolaNgn, 45_000m, ada.Id, Key(), now.AddDays(-12), "Aso ebi for the wedding"));
        transactions.Add(WalletTransaction.Transfer(adaEur, bolaEur, 60m, ada.Id, Key(), now.AddDays(-5), "Concert tickets"));
        transactions.Add(WalletTransaction.Transfer(bolaEur, adaEur, 18m, bola.Id, Key(), now.AddDays(-2), "Uber split"));

        // Every debit/credit above created a ledger entry on its wallet; save them all.
        transactions.AddEntries(new[] { adaEur, adaNgn, bolaEur, bolaNgn }.SelectMany(w => w.Entries));

        await unitOfWork.CommitAsync(CancellationToken.None);
        logger.LogInformation("Demo data created: 2 users, 4 wallets, 9 transactions.");
    }
}
