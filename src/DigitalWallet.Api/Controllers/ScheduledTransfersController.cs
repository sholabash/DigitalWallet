using DigitalWallet.Application.DTOs;
using DigitalWallet.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

[ApiController]
[Route("api/scheduled-transfers")]
[Authorize]
public sealed class ScheduledTransfersController(ScheduledTransferService schedules) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ScheduledTransferResponse>> List(CancellationToken cancellationToken) =>
        schedules.ListAsync(cancellationToken);

    [HttpPost]
    public async Task<ActionResult<ScheduledTransferResponse>> Create(
        CreateScheduledTransferRequest request, CancellationToken cancellationToken)
    {
        var created = await schedules.CreateAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Stops future payments. Past payments are not affected.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        await schedules.CancelAsync(id, cancellationToken);
        return NoContent();
    }
}
