using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DigitalWallet.IntegrationTests;

/// <summary>The admin area: who can get in, what admins see, and the audited actions.</summary>
public sealed class AdminApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "CorrectHorse123!";

    [Theory]
    [InlineData("/api/admin/overview")]
    [InlineData("/api/admin/users")]
    [InlineData("/api/admin/transactions")]
    [InlineData("/api/admin/reconciliation")]
    [InlineData("/api/admin/audit-log")]
    public async Task AdminEndpoints_RejectNormalCustomers_With403(string url)
    {
        var (customer, _) = await RegisterAsync();

        var response = await customer.GetAsync(url);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoints_WithoutToken_Return401()
    {
        var response = await factory.CreateClient().GetAsync("/api/admin/overview");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Admin_SeesEveryonesTransactions_AndCanSearchThem()
    {
        var admin = await CreateAdminAsync();
        var (sender, senderUser) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 500m);
        await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 120m, note = "Laptop" });

        var found = await ReadAsync<PagedResult<AdminTransactionResponse>>(
            await admin.GetAsync($"/api/admin/transactions?search={Uri.EscapeDataString(senderUser.Email)}&type=Transfer"));

        var transfer = Assert.Single(found.Items);
        Assert.Equal(120m, transfer.Amount);
        Assert.Equal(senderUser.Email, transfer.FromEmail);
        Assert.Equal("Laptop", transfer.Note);

        var overview = await ReadAsync<AdminOverviewResponse>(await admin.GetAsync("/api/admin/overview"));
        Assert.True(overview.TotalUsers >= 3);
        Assert.Equal(14, overview.Last14Days.Count);
        Assert.Contains(overview.Currencies, c => c.Currency == "EUR" && c.TotalBalance >= 500m);

        var detail = await ReadAsync<AdminUserDetailResponse>(await admin.GetAsync($"/api/admin/users/{senderUser.UserId}"));
        Assert.Equal(380m, Assert.Single(detail.Wallets).Balance);
        Assert.Equal(2, detail.RecentTransactions.Count); // the top-up and the transfer
    }

    [Fact]
    public async Task Admin_FreezesAWallet_TheCustomerCantSend_AndItIsAudited()
    {
        var admin = await CreateAdminAsync();
        var (customer, _) = await RegisterAsync();
        var (other, _) = await RegisterAsync();
        var wallet = await GetMainWalletAsync(customer);
        var otherWallet = await GetMainWalletAsync(other);
        await TopUpAsync(customer, wallet.Id, 100m);

        var frozen = await ReadAsync<AdminWalletResponse>(
            await admin.PostAsJsonAsync($"/api/admin/wallets/{wallet.Id}/freeze", new { reason = "Suspected fraud" }));
        Assert.True(frozen.IsFrozen);

        var blocked = await PostWithKeyAsync(customer, "/api/transfers", new { fromWalletId = wallet.Id, toWalletId = otherWallet.Id, amount = 10m });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);

        var log = await ReadAsync<PagedResult<AuditEntryResponse>>(await admin.GetAsync("/api/admin/audit-log?pageSize=100"));
        var entry = Assert.Single(log.Items, e => e.TargetId == wallet.Id);
        Assert.Equal("FreezeWallet", entry.Action);
        Assert.Equal("Suspected fraud", entry.Reason);
    }

    [Fact]
    public async Task FreezeWithoutAReason_Returns400()
    {
        var admin = await CreateAdminAsync();
        var (customer, _) = await RegisterAsync();
        var wallet = await GetMainWalletAsync(customer);

        var response = await admin.PostAsJsonAsync($"/api/admin/wallets/{wallet.Id}/freeze", new { reason = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SuspendedUser_IsLockedOutImmediately_AndCanComeBackWhenReactivated()
    {
        var admin = await CreateAdminAsync();
        var (customer, user) = await RegisterAsync();
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync("/api/wallets")).StatusCode);

        await admin.PostAsJsonAsync($"/api/admin/users/{user.UserId}/suspend", new { reason = "KYC documents expired" });

        // The token they already have stops working at once...
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/wallets")).StatusCode);
        // ...and they can't log in again.
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = Password });
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);

        await admin.PostAsJsonAsync($"/api/admin/users/{user.UserId}/reactivate", new { reason = "Documents received" });
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync("/api/wallets")).StatusCode);
    }

    [Fact]
    public async Task Reconciliation_FindsNoMismatches()
    {
        var admin = await CreateAdminAsync();
        var (customer, _) = await RegisterAsync();
        await TopUpAsync(customer, (await GetMainWalletAsync(customer)).Id, 75m);

        var result = await ReadAsync<ReconciliationResponse>(await admin.GetAsync("/api/admin/reconciliation"));

        Assert.True(result.WalletsChecked > 0);
        Assert.Empty(result.Issues);
    }

    // ---------------- Helpers ----------------

    /// <summary>Registers a user, promotes them like start-up would, then logs in for a token with role = Admin.</summary>
    private async Task<HttpClient> CreateAdminAsync()
    {
        var (_, user) = await RegisterAsync();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var bootstrapper = scope.ServiceProvider.GetRequiredService<AdminBootstrapper>();
            await bootstrapper.PromoteAsync([user.Email], CancellationToken.None);
        }

        var client = factory.CreateClient();
        var login = await ReadAsync<AuthResponse>(
            await client.PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = Password }));
        Assert.Equal("Admin", login.Role);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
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
