using System.Text.Json;
using DigitalWallet.Application.DTOs;
using Microsoft.JSInterop;

namespace DigitalWallet.Web.Services;

/// <summary>
/// Remembers who is logged in. The session is also saved in the browser's localStorage,
/// so a page refresh keeps you logged in until the token expires.
/// </summary>
/// <remarks>
/// Trade-off worth knowing for interviews: localStorage can be read by JavaScript, so an
/// XSS bug could steal the token. Banks often use an HttpOnly cookie + a server-side
/// "backend for frontend" instead. For a portfolio demo, localStorage keeps things simple.
/// </remarks>
public sealed class AuthState(IJSRuntime js)
{
    private const string StorageKey = "digitalwallet.session";

    private AuthResponse? _session;

    public string? AccessToken => IsLoggedIn ? _session!.AccessToken : null;
    public string FullName => _session?.FullName ?? string.Empty;
    public string FirstName => FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
    public string Email => _session?.Email ?? string.Empty;

    /// <summary>
    /// Only used to SHOW or HIDE the admin menu. The real protection is on the API: even if
    /// someone edits localStorage to say "Admin", every /api/admin call still returns 403.
    /// </summary>
    public bool IsAdmin => IsLoggedIn && _session!.Role == "Admin";

    /// <summary>Logged in = we have a token AND it hasn't expired yet.</summary>
    public bool IsLoggedIn => _session is not null && _session.ExpiresAtUtc > DateTime.UtcNow;

    /// <summary>Raised on login/logout so the header (name, Log out button) re-draws.</summary>
    public event Action? Changed;

    public async Task LoadAsync()
    {
        var json = await js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
        if (string.IsNullOrEmpty(json))
            return;

        try
        {
            _session = JsonSerializer.Deserialize<AuthResponse>(json);
        }
        catch (JsonException)
        {
            _session = null; // corrupted value: just start logged out
        }

        if (!IsLoggedIn)
            await LogoutAsync(); // token expired while the tab was closed
    }

    public async Task LoginAsync(AuthResponse session)
    {
        _session = session;
        await js.InvokeVoidAsync("localStorage.setItem", StorageKey, JsonSerializer.Serialize(session));
        Changed?.Invoke();
    }

    public async Task LogoutAsync()
    {
        _session = null;
        await js.InvokeVoidAsync("localStorage.removeItem", StorageKey);
        Changed?.Invoke();
    }
}
