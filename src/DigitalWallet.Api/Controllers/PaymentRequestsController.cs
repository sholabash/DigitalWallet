using System.ComponentModel.DataAnnotations;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using DigitalWallet.Domain.Wallets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

[ApiController]
[Route("api/payment-requests")]
[Authorize]
public sealed class PaymentRequestsController(PaymentRequestService requests) : ControllerBase
{
    /// <summary>Requests I sent and requests waiting for me to pay.</summary>
    [HttpGet]
    public Task<IReadOnlyList<PaymentRequestResponse>> List(CancellationToken cancellationToken) =>
        requests.ListAsync(cancellationToken);

    /// <summary>Ask someone (by email) to pay into one of my wallets.</summary>
    [HttpPost]
    public async Task<ActionResult<PaymentRequestResponse>> Create(
        CreatePaymentRequestRequest request, CancellationToken cancellationToken)
    {
        var created = await requests.CreateAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Pay a request. Needs an Idempotency-Key, exactly like a transfer.</summary>
    [HttpPost("{id:guid}/pay")]
    public async Task<ActionResult<TransactionResponse>> Pay(
        Guid id,
        PayRequestRequest request,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(WalletTransaction.MaxIdempotencyKeyLength)]
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var transaction = await requests.PayAsync(id, request, idempotencyKey, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, transaction);
    }

    [HttpPost("{id:guid}/decline")]
    public async Task<IActionResult> Decline(Guid id, CancellationToken cancellationToken)
    {
        await requests.DeclineAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        await requests.CancelAsync(id, cancellationToken);
        return NoContent();
    }
}
