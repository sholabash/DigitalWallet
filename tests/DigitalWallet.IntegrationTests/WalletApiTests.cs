using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DigitalWallet.Application.DTOs;

namespace DigitalWallet.IntegrationTests;

/// <summary>
/// End-to-end tests over HTTP. IClassFixture shares ONE database and API for all tests
/// in this class; each test registers fresh users, so tests don't affect each other.
/// </summary>
public sealed class WalletApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "CorrectHorse123!";

    // ---------------- Auth ----------------

    [Fact]
    public async Task Register_ReturnsToken_AndOpensAFirstWallet()
    {
        var (client, user) = await RegisterAsync("NGN");

        Assert.False(string.IsNullOrWhiteSpace(user.AccessToken));
        var wallet = await GetMainWalletAsync(client);
        Assert.Equal("NGN", wallet.Currency);
        Assert.Equal(0m, wallet.Balance);
    }

    [Fact]
    public async Task Register_SameEmailTwice_Returns409()
    {
        var client = factory.CreateClient();
        var body = new { email = NewEmail(), fullName = "Test User", password = Password };

        var first = await client.PostAsJsonAsync("/api/auth/register", body);
        var second = await client.PostAsJsonAsync("/api/auth/register", body);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var (_, user) = await RegisterAsync();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = "wrong-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wallets_WithoutToken_Returns401()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/wallets");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------------- Money ----------------

    [Fact]
    public async Task TopUp_ThenTransfer_MovesMoney_AndWritesTheLedger()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);

        await TopUpAsync(sender, from.Id, 100m);
        var transfer = await PostWithKeyAsync(sender, "/api/transfers",
            new { fromWalletId = from.Id, toWalletId = to.Id, amount = 30m });

        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);
        Assert.Equal(70m, (await GetMainWalletAsync(sender)).Balance);
        Assert.Equal(30m, (await GetMainWalletAsync(receiver)).Balance);

        // History is newest first: the transfer debit, then the top-up credit.
        var history = await ReadAsync<PagedResult<LedgerEntryResponse>>(
            await sender.GetAsync($"/api/wallets/{from.Id}/entries"));
        Assert.Equal(2, history.TotalCount);
        Assert.Equal("Debit", history.Items[0].Type);
        Assert.Equal(70m, history.Items[0].BalanceAfter);
        Assert.Equal("Credit", history.Items[1].Type);
    }

    [Fact]
    public async Task Transfer_MoreThanTheBalance_Returns422_AndNothingChanges()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 10m);

        var response = await PostWithKeyAsync(sender, "/api/transfers",
            new { fromWalletId = from.Id, toWalletId = to.Id, amount = 50m });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(10m, (await GetMainWalletAsync(sender)).Balance);
        Assert.Equal(0m, (await GetMainWalletAsync(receiver)).Balance);
    }

    [Fact]
    public async Task Transfer_FromSomeoneElsesWallet_Returns404()
    {
        var (victim, _) = await RegisterAsync();
        var (attacker, _) = await RegisterAsync();
        var victimWallet = await GetMainWalletAsync(victim);
        var attackerWallet = await GetMainWalletAsync(attacker);
        await TopUpAsync(victim, victimWallet.Id, 100m);

        var response = await PostWithKeyAsync(attacker, "/api/transfers",
            new { fromWalletId = victimWallet.Id, toWalletId = attackerWallet.Id, amount = 100m });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(100m, (await GetMainWalletAsync(victim)).Balance);
    }

    [Fact]
    public async Task Transfer_RetriedWithTheSameIdempotencyKey_MovesMoneyOnlyOnce()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);
        var body = new { fromWalletId = from.Id, toWalletId = to.Id, amount = 25m };

        var first = await PostWithKeyAsync(sender, "/api/transfers", body, "retry-key-1");
        var retry = await PostWithKeyAsync(sender, "/api/transfers", body, "retry-key-1");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal((await ReadAsync<TransactionResponse>(first)).Id, (await ReadAsync<TransactionResponse>(retry)).Id);
        Assert.Equal(75m, (await GetMainWalletAsync(sender)).Balance); // debited once, not twice
    }

    [Fact]
    public async Task Transfer_SameKeyButDifferentAmount_Returns409()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);

        await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 10m }, "key-x");
        var reused = await PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 99m }, "key-x");

        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
    }

    [Fact]
    public async Task ConcurrentTransfers_NeverOverspend()
    {
        // 100 in the wallet, 10 requests of 20 fired at the same moment.
        // At most 5 can succeed; the balance must never go below zero and no money is lost.
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 100m);

        var requests = Enumerable.Range(0, 10).Select(_ =>
            PostWithKeyAsync(sender, "/api/transfers", new { fromWalletId = from.Id, toWalletId = to.Id, amount = 20m }));
        var responses = await Task.WhenAll(requests);

        // Every request either succeeded, ran out of money (422), or lost a race after all retries (409).
        Assert.All(responses, r => Assert.True(
            r.StatusCode is HttpStatusCode.Created or HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict,
            $"Unexpected status {r.StatusCode}"));

        var succeeded = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.InRange(succeeded, 1, 5);

        var senderBalance = (await GetMainWalletAsync(sender)).Balance;
        var receiverBalance = (await GetMainWalletAsync(receiver)).Balance;
        Assert.Equal(100m - succeeded * 20m, senderBalance);
        Assert.Equal(succeeded * 20m, receiverBalance);
        Assert.Equal(100m, senderBalance + receiverBalance); // money is conserved
    }

    [Fact]
    public async Task FindRecipient_ByEmail_ReturnsTheirWalletAndAShortName()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, receiverUser) = await RegisterAsync();
        var receiverWallet = await GetMainWalletAsync(receiver);

        var recipient = await ReadAsync<RecipientResponse>(await sender.GetAsync(
            $"/api/wallets/recipient?email={Uri.EscapeDataString(receiverUser.Email)}&currency=EUR"));

        Assert.Equal(receiverWallet.Id, recipient.WalletId);
        Assert.Equal("Test U.", recipient.DisplayName); // "Test User" shortened - full name never exposed
    }

    [Fact]
    public async Task FindRecipient_UnknownEmail_Returns404()
    {
        var (sender, _) = await RegisterAsync();

        var response = await sender.GetAsync("/api/wallets/recipient?email=nobody-here@example.com&currency=EUR");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Exchange_BetweenMyWallets_UsesTheQuotedRate()
    {
        var (client, _) = await RegisterAsync(); // starts with a EUR wallet
        var euros = await GetMainWalletAsync(client);
        var naira = await ReadAsync<WalletResponse>(await client.PostAsJsonAsync("/api/wallets", new { currency = "NGN" }));
        await TopUpAsync(client, euros.Id, 100m);

        var quote = await ReadAsync<ExchangeQuoteResponse>(
            await client.GetAsync("/api/exchange/quote?from=EUR&to=NGN&amount=10"));
        var response = await PostWithKeyAsync(client, "/api/exchange",
            new { fromWalletId = euros.Id, toWalletId = naira.Id, amount = 10m });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var wallets = await ReadAsync<List<WalletResponse>>(await client.GetAsync("/api/wallets"));
        Assert.Equal(90m, wallets.Single(w => w.Currency == "EUR").Balance);
        Assert.Equal(quote.ToAmount, wallets.Single(w => w.Currency == "NGN").Balance);
    }

    [Fact]
    public async Task Transfer_Note_ShowsInTheReceiversHistory()
    {
        var (sender, _) = await RegisterAsync();
        var (receiver, _) = await RegisterAsync();
        var from = await GetMainWalletAsync(sender);
        var to = await GetMainWalletAsync(receiver);
        await TopUpAsync(sender, from.Id, 50m);

        await PostWithKeyAsync(sender, "/api/transfers",
            new { fromWalletId = from.Id, toWalletId = to.Id, amount = 20m, note = "Rent for March" });

        var history = await ReadAsync<PagedResult<LedgerEntryResponse>>(
            await receiver.GetAsync($"/api/wallets/{to.Id}/entries"));
        var entry = Assert.Single(history.Items);
        Assert.Equal("Transfer", entry.TransactionType);
        Assert.Equal("Rent for March", entry.Note);
    }

    [Fact]
    public async Task Statement_IsACsvFile()
    {
        var (client, _) = await RegisterAsync();
        var wallet = await GetMainWalletAsync(client);
        await TopUpAsync(client, wallet.Id, 25m);

        var response = await client.GetAsync($"/api/wallets/{wallet.Id}/statement?days=30");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var csv = await response.Content.ReadAsStringAsync();
        Assert.Contains("Date (UTC),Direction,Transaction", csv);
        Assert.Contains("TopUp", csv);
        Assert.Contains("25.00", csv);
    }

    // ---------------- Helpers ----------------

    private static string NewEmail() => $"user-{Guid.NewGuid():N}@example.com";

    /// <summary>Registers a new user and returns a client that sends their token.</summary>
    private async Task<(HttpClient Client, AuthResponse User)> RegisterAsync(string currency = "EUR")
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email = NewEmail(), fullName = "Test User", password = Password, currency });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await ReadAsync<AuthResponse>(response);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        return (client, user);
    }

    private static async Task<WalletResponse> GetMainWalletAsync(HttpClient client)
    {
        var wallets = await ReadAsync<List<WalletResponse>>(await client.GetAsync("/api/wallets"));
        return Assert.Single(wallets);
    }

    private static async Task TopUpAsync(HttpClient client, Guid walletId, decimal amount)
    {
        var response = await PostWithKeyAsync(client, $"/api/wallets/{walletId}/top-ups", new { amount });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static Task<HttpResponseMessage> PostWithKeyAsync(HttpClient client, string url, object body, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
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
