using DigitalWallet.Api.Security;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

/// <summary>
/// The back office. [Authorize(Policy = Admin)] on the class means EVERY endpoint here returns
/// 401 without a token and 403 for a normal customer's token - no endpoint can forget the check.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = AuthPolicies.Admin)]
public sealed class AdminController(AdminService admin) : ControllerBase
{
    // ---------------- Monitoring ----------------

    /// <summary>Headline numbers: users, wallets, money held, volumes, last 14 days.</summary>
    [HttpGet("overview")]
    public Task<AdminOverviewResponse> Overview(CancellationToken cancellationToken) =>
        admin.GetOverviewAsync(cancellationToken);

    [HttpGet("users")]
    public Task<PagedResult<AdminUserResponse>> GetUsers(
        CancellationToken cancellationToken, [FromQuery] string? search = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        admin.GetUsersAsync(search, page, pageSize, cancellationToken);

    /// <summary>One user: profile, wallets and their 20 latest transactions.</summary>
    [HttpGet("users/{id:guid}")]
    public Task<AdminUserDetailResponse> GetUser(Guid id, CancellationToken cancellationToken) =>
        admin.GetUserAsync(id, cancellationToken);

    /// <summary>
    /// Every transaction on the platform, newest first. All filters optional:
    /// ?type=Transfer&amp;currency=EUR&amp;from=2026-12-01&amp;to=2026-12-31&amp;minAmount=1000&amp;search=ade
    /// </summary>
    [HttpGet("transactions")]
    public Task<PagedResult<AdminTransactionResponse>> Transactions(
        CancellationToken cancellationToken,
        [FromQuery] string? type = null, [FromQuery] string? currency = null,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null,
        [FromQuery] decimal? minAmount = null, [FromQuery] string? search = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        admin.GetTransactionsAsync(type, currency, from, to, minAmount, search, page, pageSize, cancellationToken);

    /// <summary>Checks every wallet's balance against its ledger. Should always return 0 issues.</summary>
    [HttpGet("reconciliation")]
    public Task<ReconciliationResponse> Reconciliation(CancellationToken cancellationToken) =>
        admin.ReconcileAsync(cancellationToken);

    [HttpGet("audit-log")]
    public Task<PagedResult<AuditEntryResponse>> AuditLog(
        CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        admin.GetAuditLogAsync(page, pageSize, cancellationToken);

    // ---------------- Actions (each needs a reason, saved in the audit log) ----------------

    [HttpPost("wallets/{id:guid}/freeze")]
    public Task<AdminWalletResponse> FreezeWallet(Guid id, AdminActionRequest request, CancellationToken cancellationToken) =>
        admin.SetWalletFrozenAsync(id, frozen: true, request.Reason, cancellationToken);

    [HttpPost("wallets/{id:guid}/unfreeze")]
    public Task<AdminWalletResponse> UnfreezeWallet(Guid id, AdminActionRequest request, CancellationToken cancellationToken) =>
        admin.SetWalletFrozenAsync(id, frozen: false, request.Reason, cancellationToken);

    [HttpPost("users/{id:guid}/suspend")]
    public async Task<IActionResult> SuspendUser(Guid id, AdminActionRequest request, CancellationToken cancellationToken)
    {
        await admin.SetUserSuspendedAsync(id, suspended: true, request.Reason, cancellationToken);
        return NoContent();
    }

    [HttpPost("users/{id:guid}/reactivate")]
    public async Task<IActionResult> ReactivateUser(Guid id, AdminActionRequest request, CancellationToken cancellationToken)
    {
        await admin.SetUserSuspendedAsync(id, suspended: false, request.Reason, cancellationToken);
        return NoContent();
    }
}
