using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CA.Identity.Controllers;

/// <summary>Health check endpoint for the Identity service.</summary>
[ApiController]
[AllowAnonymous]
[DisableRateLimiting]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>Get the health status of the Identity service.</summary>
    [HttpGet]
    public IActionResult Get() => Ok(new { status = "ok" });
}
