using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CA.TenantManagement.Controllers;

/// <summary>Health check endpoint for the Tenant Management service.</summary>
[ApiController]
[AllowAnonymous]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>Get the health status of the Tenant Management service.</summary>
    [HttpGet]
    public IActionResult Get() => Ok(new { status = "ok" });
}
