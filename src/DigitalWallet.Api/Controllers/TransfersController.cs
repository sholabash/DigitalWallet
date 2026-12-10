using System.ComponentModel.DataAnnotations;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using DigitalWallet.Domain.Wallets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

[ApiController]
[Route("api/transfers")]
[Authorize]
public sealed class TransfersController(TransferService transfers) : ControllerBase
{
    /// <summary>
    /// Send money from one of my wallets to another wallet.
    /// Send the same Idempotency-Key when retrying, and the money moves only once.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<TransactionResponse>> Create(
        TransferRequest request,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(WalletTransaction.MaxIdempotencyKeyLength)]
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var transaction = await transfers.TransferAsync(request, idempotencyKey, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, transaction);
    }
}
