using CA.DAL;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Controllers;

/// <summary>Health check endpoint that verifies database connectivity.</summary>
[ApiController]
[Authorize]
[Route("api/db")]
public sealed class DbPingController : ControllerBase
{
    private readonly IDataAccess _dataAccess;

    public DbPingController(IDataAccess dataAccess)
    {
        _dataAccess = dataAccess;
    }

    /// <summary>Ping the database to verify connectivity.</summary>
    [HttpGet("ping")]
    public async Task<IActionResult> Ping(CancellationToken cancellationToken)
    {
        var row = await _dataAccess.QueryFirstOrDefaultAsync<DbPingRow>(
            "SELECT 1 AS Value",
            param: null,
            cancellationToken: cancellationToken);
        return Ok(row);
    }

    /// <summary>Response row model for database ping.</summary>
    public sealed class DbPingRow
    {
        /// <summary>The returned value (always 1 on success).</summary>
        public int Value { get; set; }
    }
}
