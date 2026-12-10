using Microsoft.AspNetCore.Mvc;

namespace DigitalWallet.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HealthController : ControllerBase
{
    // GET /api/health -> 200 OK. Used by Docker and CI to check the API is alive.
    [HttpGet]
    public IActionResult Get() => Ok(new { status = "healthy" });
}
