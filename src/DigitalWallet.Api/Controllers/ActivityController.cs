using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

[ApiController]
[Route("api/activity")]
[Authorize]
public sealed class ActivityController(WalletService wallets) : ControllerBase
{
    /// <summary>
    /// Every money movement across all my wallets, newest first. All filters are optional:
    /// GET api/activity?walletId=...&amp;type=Transfer&amp;direction=Out&amp;from=2026-12-01&amp;to=2026-12-31&amp;search=rent
    /// </summary>
    [HttpGet]
    public Task<PagedResult<ActivityItemResponse>> Get(
        CancellationToken cancellationToken,
        [FromQuery] Guid? walletId = null,
        [FromQuery] string? type = null,
        [FromQuery] string? direction = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20) =>
        wallets.GetActivityAsync(walletId, type, direction, from, to, search, page, pageSize, cancellationToken);
}
