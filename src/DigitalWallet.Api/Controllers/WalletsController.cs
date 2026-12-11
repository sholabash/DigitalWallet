using System.ComponentModel.DataAnnotations;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using DigitalWallet.Domain.Wallets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

[ApiController]
[Route("api/wallets")]
[Authorize] // every endpoint here needs a valid token
public sealed class WalletsController(WalletService wallets) : ControllerBase
{
    /// <summary>All wallets of the logged-in user.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<WalletResponse>>> GetMine(CancellationToken cancellationToken) =>
        Ok(await wallets.GetMyWalletsAsync(cancellationToken));

    /// <summary>One of my wallets.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<WalletResponse>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await wallets.GetMyWalletAsync(id, cancellationToken));

    /// <summary>Find someone's wallet by email, before sending them money.</summary>
    [HttpGet("recipient")]
    public async Task<ActionResult<RecipientResponse>> FindRecipient(
        [FromQuery, Required] string email,
        [FromQuery, Required] string currency,
        CancellationToken cancellationToken) =>
        Ok(await wallets.FindRecipientAsync(email, currency, cancellationToken));

    /// <summary>Open a wallet in another currency.</summary>
    [HttpPost]
    public async Task<ActionResult<WalletResponse>> Open(OpenWalletRequest request, CancellationToken cancellationToken)
    {
        var wallet = await wallets.OpenWalletAsync(request, cancellationToken);
        // 201 Created + a Location header pointing to GET /api/wallets/{id}
        return CreatedAtAction(nameof(GetById), new { id = wallet.Id }, wallet);
    }

    /// <summary>Wallet history (ledger entries), newest first, one page at a time.</summary>
    [HttpGet("{id:guid}/entries")]
    public async Task<ActionResult<PagedResult<LedgerEntryResponse>>> GetEntries(
        Guid id, CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Ok(await wallets.GetHistoryAsync(id, page, pageSize, cancellationToken));

    /// <summary>Download a CSV statement of the last N days (default 90), oldest first.</summary>
    [HttpGet("{id:guid}/statement")]
    public async Task<IActionResult> DownloadStatement(
        Guid id, CancellationToken cancellationToken, [FromQuery] int days = 90)
    {
        var statement = await wallets.GetStatementAsync(id, days, cancellationToken);
        // File(...) sets Content-Type and "Content-Disposition: attachment", so browsers save it.
        return File(statement.Content, "text/csv", statement.FileName);
    }

    /// <summary>Add money to one of my wallets. Requires an Idempotency-Key header.</summary>
    [HttpPost("{id:guid}/top-ups")]
    public async Task<ActionResult<TransactionResponse>> TopUp(
        Guid id,
        TopUpRequest request,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(WalletTransaction.MaxIdempotencyKeyLength)]
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var transaction = await wallets.TopUpAsync(id, request, idempotencyKey, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, transaction);
    }

    // ---------------- Wallet controls ----------------

    /// <summary>Freeze: nothing can leave this wallet until it is unfrozen. Money can still come in.</summary>
    [HttpPost("{id:guid}/freeze")]
    public Task<WalletResponse> Freeze(Guid id, CancellationToken cancellationToken) =>
        wallets.SetFrozenAsync(id, frozen: true, cancellationToken);

    [HttpPost("{id:guid}/unfreeze")]
    public Task<WalletResponse> Unfreeze(Guid id, CancellationToken cancellationToken) =>
        wallets.SetFrozenAsync(id, frozen: false, cancellationToken);

    /// <summary>Set the daily sending limit, or send { "dailyLimit": null } to remove it.</summary>
    [HttpPut("{id:guid}/daily-limit")]
    public Task<WalletResponse> SetDailyLimit(Guid id, SetDailyLimitRequest request, CancellationToken cancellationToken) =>
        wallets.SetDailyLimitAsync(id, request.DailyLimit, cancellationToken);

    // ---------------- Insights ----------------

    /// <summary>Money in vs out per month for the last N months (1-12), plus today's sending.</summary>
    [HttpGet("{id:guid}/insights")]
    public Task<InsightsResponse> Insights(Guid id, CancellationToken cancellationToken, [FromQuery] int months = 6) =>
        wallets.GetInsightsAsync(id, months, cancellationToken);
}
