using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DigitalWallet.IntegrationTests;

/// <summary>End-to-end tests for freeze/limits, insights, activity, payment requests and schedules.</summary>
public sealed class NewFeatureApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "CorrectHorse123!";

    // ---------------- Freeze + daily limit ----------------

    [Fact]
    public async Task FrozenWallet_CannotSend_UntilUnfrozen()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);

        var frozen = await ReadAsync<WalletResponse>(await sender.PostAsync($"/api/wallets/{from.Id}/freeze", null));
        Assert.True(frozen.IsFrozen);

        var blocked = await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 10m });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);

        await sender.PostAsync($"/api/wallets/{from.Id}/unfreeze", null);
        var allowed = await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 10m });
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
    }

    [Fact]
    public async Task DailyLimit_BlocksTheTransferThatGoesOverIt()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);
        await sender.PutAsJsonAsync($"/api/wallets/{from.Id}/daily-limit", new { dailyLimit = 50m });

        var first = await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 40m });
        var second = await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 20m });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, second.StatusCode);
        Assert.Equal(60m, (await GetMainWalletAsync(sender)).Balance);

        var insights = await ReadAsync<InsightsResponse>(await sender.GetAsync($"/api/wallets/{from.Id}/insights?months=3"));
        Assert.Equal(40m, insights.SentToday);
        Assert.Equal(50m, insights.DailyLimit);
    }

    // ---------------- Insights + activity ----------------

    [Fact]
    public async Task Insights_ShowThisMonthsMoneyInAndOut()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);
        await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 30m });

        var insights = await ReadAsync<InsightsResponse>(await sender.GetAsync($"/api/wallets/{from.Id}/insights?months=6"));

        Assert.Equal(6, insights.Months.Count); // empty months are filled with zeros
        var thisMonth = insights.Months[^1];
        Assert.Equal(100m, thisMonth.MoneyIn);
        Assert.Equal(30m, thisMonth.MoneyOut);
    }

    [Fact]
    public async Task Activity_FiltersByDirectionAndNote()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);
        await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 30m, note = "December rent" });

        var all = await ReadAsync<PagedResult<ActivityItemResponse>>(await sender.GetAsync("/api/activity"));
        var outOnly = await ReadAsync<PagedResult<ActivityItemResponse>>(await sender.GetAsync("/api/activity?direction=Out"));
        var search = await ReadAsync<PagedResult<ActivityItemResponse>>(await sender.GetAsync("/api/activity?search=RENT"));
        var noMatch = await ReadAsync<PagedResult<ActivityItemResponse>>(await sender.GetAsync("/api/activity?search=100%25"));

        Assert.Equal(2, all.TotalCount);
        Assert.Equal(30m, Assert.Single(outOnly.Items).Amount);
        Assert.Equal("December rent", Assert.Single(search.Items).Note); // case-insensitive
        Assert.Equal(0, noMatch.TotalCount); // "%" is matched literally, not as a wildcard
    }

    // ---------------- Payment requests ----------------

    [Fact]
    public async Task PaymentRequest_Paid_MovesMoney_AndCannotBePaidTwice()
    {
        var (requester, _) = await RegisterAsync();
        var (payer, payerUser) = await RegisterAsync();
        var requesterWallet = await GetMainWalletAsync(requester);
        var payerWallet = await GetMainWalletAsync(payer);
        await TopUpAsync(payer, payerWallet.Id, 100m);

        var created = await ReadAsync<PaymentRequestResponse>(await requester.PostAsJsonAsync("/api/payment-requests",
            new { payerEmail = payerUser.Email, toWalletId = requesterWallet.Id, amount = 25m, note = "Dinner" }));

        var incoming = Assert.Single(await ReadAsync<List<PaymentRequestResponse>>(await payer.GetAsync("/api/payment-requests")));
        Assert.Equal("Incoming", incoming.Direction);
        Assert.Equal("Pending", incoming.Status);

        var paid = await PostWithKeyAsync(payer, $"/api/payment-requests/{created.Id}/pay", new { fromWalletId = payerWallet.Id });
        var again = await PostWithKeyAsync(payer, $"/api/payment-requests/{created.Id}/pay", new { fromWalletId = payerWallet.Id });

        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode); // already paid
        Assert.Equal(75m, (await GetMainWalletAsync(payer)).Balance);
        Assert.Equal(25m, (await GetMainWalletAsync(requester)).Balance);

        var mine = Assert.Single(await ReadAsync<List<PaymentRequestResponse>>(await requester.GetAsync("/api/payment-requests")));
        Assert.Equal("Paid", mine.Status);
    }

    [Fact]
    public async Task PaymentRequest_OnlyThePayerCanPayIt()
    {
        var (requester, _) = await RegisterAsync();
        var (payer, payerUser) = await RegisterAsync();
        var (stranger, _) = await RegisterAsync();
        var requesterWallet = await GetMainWalletAsync(requester);
        var strangerWallet = await GetMainWalletAsync(stranger);
        await TopUpAsync(stranger, strangerWallet.Id, 100m);

        var created = await ReadAsync<PaymentRequestResponse>(await requester.PostAsJsonAsync("/api/payment-requests",
            new { payerEmail = payerUser.Email, toWalletId = requesterWallet.Id, amount = 25m }));

        var response = await PostWithKeyAsync(stranger, $"/api/payment-requests/{created.Id}/pay", new { fromWalletId = strangerWallet.Id });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(100m, (await GetMainWalletAsync(stranger)).Balance);
    }

    // ---------------- Scheduled transfers ----------------

    [Fact]
    public async Task ScheduledTransfer_RunsOncePerSlot_EvenIfTheJobRunsTwice()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var schedule = await ReadAsync<ScheduledTransferResponse>(await sender.PostAsJsonAsync("/api/scheduled-transfers",
            new { fromWalletId = from.Id, toWalletId = to.Id, amount = 15m, frequency = "Monthly", firstRunDate = today.ToString("yyyy-MM-dd") }));

        // Run the job ourselves (the background worker is switched off in tests).
        await RunScheduledJobAsync();
        await RunScheduledJobAsync();

        Assert.Equal(85m, (await GetMainWalletAsync(sender)).Balance); // sent once, not twice
        Assert.Equal(15m, (await GetMainWalletAsync(receiver)).Balance);

        var after = Assert.Single(await ReadAsync<List<ScheduledTransferResponse>>(await sender.GetAsync("/api/scheduled-transfers")));
        Assert.Equal("Sent", after.LastResult);
        Assert.Equal(schedule.NextRunUtc.AddMonths(1), after.NextRunUtc);
    }

    [Fact]
    public async Task ScheduledTransfer_WithoutEnoughMoney_IsSkipped_AndRecorded()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);

        await ReadAsync<ScheduledTransferResponse>(await sender.PostAsJsonAsync("/api/scheduled-transfers",
            new { fromWalletId = from.Id, toWalletId = to.Id, amount = 15m, frequency = "Weekly" }));

        await RunScheduledJobAsync();

        var after = Assert.Single(await ReadAsync<List<ScheduledTransferResponse>>(await sender.GetAsync("/api/scheduled-transfers")));
        Assert.StartsWith("Failed", after.LastResult);
        Assert.True(after.IsActive); // it will try again next week
        Assert.Equal(0m, (await GetMainWalletAsync(receiver)).Balance);
    }

    // ---------------- Helpers ----------------

    private async Task RunScheduledJobAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ScheduledTransferService>();
        await service.RunDueAsync(DateTime.UtcNow.AddMinutes(1), CancellationToken.None);
    }

    private async Task<(HttpClient Client, AuthResponse User)> RegisterAsync(string currency = "EUR")
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email = $"user-{Guid.NewGuid():N}@example.com", fullName = "Test User", password = Password, currency });

        var user = await ReadAsync<AuthResponse>(response);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        return (client, user);
    }

    private static async Task<WalletResponse> GetMainWalletAsync(HttpClient client) =>
        Assert.Single(await ReadAsync<List<WalletResponse>>(await client.GetAsync("/api/wallets")));

    private static async Task TopUpAsync(HttpClient client, Guid walletId, decimal amount) =>
        Assert.Equal(HttpStatusCode.Created,
            (await PostWithKeyAsync(client, $"/api/wallets/{walletId}/top-ups", new { amount })).StatusCode);

    private static Task<HttpResponseMessage> PostWithKeyAsync(HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            Assert.Fail($"Expected success but got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

        return await response.Content.ReadFromJsonAsync<T>()
            ?? throw new InvalidOperationException("Response body was empty.");
    }
}
