using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DigitalWallet.Application.DTOs;
using Microsoft.AspNetCore.Components;

namespace DigitalWallet.Web.Services;

/// <summary>
/// One method per API endpoint. Pages call these instead of building HTTP requests,
/// so the token, the Idempotency-Key header and error handling live in ONE place.
/// The request/response types come from the Application project, so the web app and
/// the API can never disagree on the shape of the data.
/// </summary>
public sealed class ApiClient(HttpClient http, AuthState auth, NavigationManager navigation)
{
    // ---------- Auth ----------
    public Task<AuthResponse> RegisterAsync(string fullName, string email, string password, string currency) =>
        SendAsync<AuthResponse>(HttpMethod.Post, "api/auth/register", new { fullName, email, password, currency });

    public Task<AuthResponse> LoginAsync(string email, string password) =>
        SendAsync<AuthResponse>(HttpMethod.Post, "api/auth/login", new { email, password });

    // ---------- Wallets ----------
    public Task<List<WalletResponse>> GetWalletsAsync() =>
        SendAsync<List<WalletResponse>>(HttpMethod.Get, "api/wallets");

    public Task<WalletResponse> GetWalletAsync(Guid walletId) =>
        SendAsync<WalletResponse>(HttpMethod.Get, $"api/wallets/{walletId}");

    public Task<WalletResponse> OpenWalletAsync(string currency) =>
        SendAsync<WalletResponse>(HttpMethod.Post, "api/wallets", new { currency });

    public Task<PagedResult<LedgerEntryResponse>> GetHistoryAsync(Guid walletId, int page, int pageSize) =>
        SendAsync<PagedResult<LedgerEntryResponse>>(HttpMethod.Get, $"api/wallets/{walletId}/entries?page={page}&pageSize={pageSize}");

    public Task<RecipientResponse> FindRecipientAsync(string email, string currency) =>
        SendAsync<RecipientResponse>(HttpMethod.Get,
            $"api/wallets/recipient?email={Uri.EscapeDataString(email)}&currency={Uri.EscapeDataString(currency)}");

    // ---------- Money (these need an Idempotency-Key) ----------
    public Task<TransactionResponse> TopUpAsync(Guid walletId, decimal amount, string idempotencyKey) =>
        SendAsync<TransactionResponse>(HttpMethod.Post, $"api/wallets/{walletId}/top-ups", new { amount }, idempotencyKey);

    public Task<TransactionResponse> TransferAsync(Guid fromWalletId, Guid toWalletId, decimal amount, string? note, string idempotencyKey) =>
        SendAsync<TransactionResponse>(HttpMethod.Post, "api/transfers", new { fromWalletId, toWalletId, amount, note }, idempotencyKey);

    // ---------- Currency exchange ----------
    public Task<ExchangeQuoteResponse> GetExchangeQuoteAsync(string fromCurrency, string toCurrency, decimal amount) =>
        SendAsync<ExchangeQuoteResponse>(HttpMethod.Get,
            $"api/exchange/quote?from={fromCurrency}&to={toCurrency}&amount={amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

    public Task<TransactionResponse> ExchangeAsync(Guid fromWalletId, Guid toWalletId, decimal amount, string idempotencyKey) =>
        SendAsync<TransactionResponse>(HttpMethod.Post, "api/exchange", new { fromWalletId, toWalletId, amount }, idempotencyKey);

    // ---------- Wallet controls + insights ----------
    public Task<WalletResponse> SetFrozenAsync(Guid walletId, bool frozen) =>
        SendAsync<WalletResponse>(HttpMethod.Post, $"api/wallets/{walletId}/{(frozen ? "freeze" : "unfreeze")}");

    public Task<WalletResponse> SetDailyLimitAsync(Guid walletId, decimal? dailyLimit) =>
        SendAsync<WalletResponse>(HttpMethod.Put, $"api/wallets/{walletId}/daily-limit", new { dailyLimit });

    public Task<InsightsResponse> GetInsightsAsync(Guid walletId, int months) =>
        SendAsync<InsightsResponse>(HttpMethod.Get, $"api/wallets/{walletId}/insights?months={months}");

    // ---------- Activity (all wallets) ----------
    public Task<PagedResult<ActivityItemResponse>> GetActivityAsync(
        Guid? walletId, string? type, string? direction, DateOnly? from, DateOnly? to, string? search, int page, int pageSize)
    {
        // Only add the filters that are set: ?page=1&pageSize=20&type=Transfer...
        var query = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (walletId is { } w) query.Add($"walletId={w}");
        if (!string.IsNullOrEmpty(type)) query.Add($"type={Uri.EscapeDataString(type)}");
        if (!string.IsNullOrEmpty(direction)) query.Add($"direction={Uri.EscapeDataString(direction)}");
        if (from is { } f) query.Add($"from={f:yyyy-MM-dd}");
        if (to is { } t) query.Add($"to={t:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search.Trim())}");

        return SendAsync<PagedResult<ActivityItemResponse>>(HttpMethod.Get, "api/activity?" + string.Join("&", query));
    }

    // ---------- Payment requests ----------
    public Task<List<PaymentRequestResponse>> GetPaymentRequestsAsync() =>
        SendAsync<List<PaymentRequestResponse>>(HttpMethod.Get, "api/payment-requests");

    public Task<PaymentRequestResponse> CreatePaymentRequestAsync(string payerEmail, Guid toWalletId, decimal amount, string? note) =>
        SendAsync<PaymentRequestResponse>(HttpMethod.Post, "api/payment-requests", new { payerEmail, toWalletId, amount, note });

    public Task<TransactionResponse> PayRequestAsync(Guid requestId, Guid fromWalletId, string idempotencyKey) =>
        SendAsync<TransactionResponse>(HttpMethod.Post, $"api/payment-requests/{requestId}/pay", new { fromWalletId }, idempotencyKey);

    public Task DeclineRequestAsync(Guid requestId) => SendNoContentAsync(HttpMethod.Post, $"api/payment-requests/{requestId}/decline");

    public Task CancelRequestAsync(Guid requestId) => SendNoContentAsync(HttpMethod.Post, $"api/payment-requests/{requestId}/cancel");

    // ---------- Scheduled transfers ----------
    public Task<List<ScheduledTransferResponse>> GetScheduledTransfersAsync() =>
        SendAsync<List<ScheduledTransferResponse>>(HttpMethod.Get, "api/scheduled-transfers");

    public Task<ScheduledTransferResponse> CreateScheduledTransferAsync(
        Guid fromWalletId, Guid toWalletId, decimal amount, string frequency, DateOnly? firstRunDate, string? note) =>
        SendAsync<ScheduledTransferResponse>(HttpMethod.Post, "api/scheduled-transfers",
            new { fromWalletId, toWalletId, amount, frequency, firstRunDate, note });

    public Task CancelScheduledTransferAsync(Guid scheduleId) =>
        SendNoContentAsync(HttpMethod.Delete, $"api/scheduled-transfers/{scheduleId}");

    // ---------- Admin (the API returns 403 unless the token says role = Admin) ----------
    public Task<AdminOverviewResponse> AdminOverviewAsync() =>
        SendAsync<AdminOverviewResponse>(HttpMethod.Get, "api/admin/overview");

    public Task<PagedResult<AdminUserResponse>> AdminUsersAsync(string? search, int page, int pageSize) =>
        SendAsync<PagedResult<AdminUserResponse>>(HttpMethod.Get,
            $"api/admin/users?page={page}&pageSize={pageSize}" + (string.IsNullOrWhiteSpace(search) ? "" : $"&search={Uri.EscapeDataString(search.Trim())}"));

    public Task<AdminUserDetailResponse> AdminUserAsync(Guid userId) =>
        SendAsync<AdminUserDetailResponse>(HttpMethod.Get, $"api/admin/users/{userId}");

    public Task<PagedResult<AdminTransactionResponse>> AdminTransactionsAsync(
        string? type, string? currency, DateOnly? from, DateOnly? to, decimal? minAmount, string? search, int page, int pageSize)
    {
        var query = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (!string.IsNullOrEmpty(type)) query.Add($"type={Uri.EscapeDataString(type)}");
        if (!string.IsNullOrEmpty(currency)) query.Add($"currency={Uri.EscapeDataString(currency)}");
        if (from is { } f) query.Add($"from={f:yyyy-MM-dd}");
        if (to is { } t) query.Add($"to={t:yyyy-MM-dd}");
        if (minAmount is { } m) query.Add($"minAmount={m.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search.Trim())}");

        return SendAsync<PagedResult<AdminTransactionResponse>>(HttpMethod.Get, "api/admin/transactions?" + string.Join("&", query));
    }

    public Task<ReconciliationResponse> AdminReconcileAsync() =>
        SendAsync<ReconciliationResponse>(HttpMethod.Get, "api/admin/reconciliation");

    public Task<PagedResult<AuditEntryResponse>> AdminAuditLogAsync(int page, int pageSize) =>
        SendAsync<PagedResult<AuditEntryResponse>>(HttpMethod.Get, $"api/admin/audit-log?page={page}&pageSize={pageSize}");

    public Task<AdminWalletResponse> AdminSetWalletFrozenAsync(Guid walletId, bool frozen, string reason) =>
        SendAsync<AdminWalletResponse>(HttpMethod.Post, $"api/admin/wallets/{walletId}/{(frozen ? "freeze" : "unfreeze")}", new { reason });

    public Task AdminSetUserSuspendedAsync(Guid userId, bool suspended, string reason) =>
        SendNoContentAsync(HttpMethod.Post, $"api/admin/users/{userId}/{(suspended ? "suspend" : "reactivate")}", new { reason });

    // ---------- Statement (a file, not JSON) ----------
    public async Task<byte[]> DownloadStatementAsync(Guid walletId, int days)
    {
        using var response = await SendCoreAsync(HttpMethod.Get, $"api/wallets/{walletId}/statement?days={days}");
        return await response.Content.ReadAsByteArrayAsync();
    }

    // ---------- Shared plumbing ----------
    /// <summary>Sends a request and reads the JSON response as <typeparamref name="T"/>.</summary>
    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body = null, string? idempotencyKey = null)
    {
        using var response = await SendCoreAsync(method, url, body, idempotencyKey);
        return await response.Content.ReadFromJsonAsync<T>()
            ?? throw new ApiException((int)response.StatusCode, "The server sent an empty response.");
    }

    /// <summary>For endpoints that answer 204 No Content (nothing to read).</summary>
    private async Task SendNoContentAsync(HttpMethod method, string url, object? body = null)
    {
        using var response = await SendCoreAsync(method, url, body);
    }

    /// <summary>
    /// Builds and sends the request (token, Idempotency-Key, JSON body) and turns errors into
    /// ApiException. Returns the successful response; the caller disposes it.
    /// </summary>
    private async Task<HttpResponseMessage> SendCoreAsync(HttpMethod method, string url, object? body = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, url);

        if (body is not null)
            request.Content = JsonContent.Create(body);

        if (auth.AccessToken is { } token)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (idempotencyKey is not null)
            request.Headers.Add("Idempotency-Key", idempotencyKey);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request);
        }
        catch (HttpRequestException)
        {
            // Browsers also report CORS problems this way.
            throw new ApiException(0, $"Cannot reach the API at {http.BaseAddress}. Is it running?");
        }

        if (response.IsSuccessStatusCode)
            return response;

        using (response)
        {
            // Token expired or invalid: log out and send the user to the login page.
            if (response.StatusCode == HttpStatusCode.Unauthorized && auth.AccessToken is not null)
            {
                await auth.LogoutAsync();
                navigation.NavigateTo("login");
                throw new ApiException(401, "Your session expired. Please log in again.");
            }

            throw new ApiException((int)response.StatusCode, await ReadErrorMessageAsync(response));
        }
    }

    /// <summary>
    /// The API sends errors as Problem Details JSON. Validation errors (400) have an
    /// "errors" object; our business errors have a "detail" message.
    /// </summary>
    private static async Task<string> ReadErrorMessageAsync(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            return "Too many attempts. Please wait a minute and try again.";

        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                var messages = errors.EnumerateObject()
                    .SelectMany(field => field.Value.EnumerateArray())
                    .Select(message => message.GetString());
                return string.Join(" ", messages);
            }

            if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                return detail.GetString() ?? "Request failed.";

            if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                return title.GetString() ?? "Request failed.";
        }
        catch (JsonException)
        {
            // Body was not JSON - fall through to the generic message.
        }

        return $"Request failed ({(int)response.StatusCode}).";
    }
}
