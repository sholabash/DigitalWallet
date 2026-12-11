using System.ComponentModel.DataAnnotations;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using DigitalWallet.Domain.Wallets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

[ApiController]
[Route("api/exchange")]
[Authorize]
public sealed class ExchangeController(ExchangeService exchange) : ControllerBase
{
    /// <summary>Preview an exchange, e.g. GET /api/exchange/quote?from=EUR&amp;to=NGN&amp;amount=100. Nothing is saved.</summary>
    [HttpGet("quote")]
    public ActionResult<ExchangeQuoteResponse> Quote(
        [FromQuery, Required] string from,
        [FromQuery, Required] string to,
        [FromQuery] decimal amount) =>
        Ok(exchange.Quote(from, to, amount));

    /// <summary>Convert money between two of my wallets. Requires an Idempotency-Key header.</summary>
    [HttpPost]
    public async Task<ActionResult<TransactionResponse>> Create(
        ExchangeRequest request,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(WalletTransaction.MaxIdempotencyKeyLength)]
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var transaction = await exchange.ExchangeAsync(request, idempotencyKey, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, transaction);
    }
}
