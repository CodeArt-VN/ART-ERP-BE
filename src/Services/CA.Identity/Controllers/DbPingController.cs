using ART.ERP.DAL;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Controllers;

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

    [HttpGet("ping")]
    public async Task<IActionResult> Ping(CancellationToken cancellationToken)
    {
        var row = await _dataAccess.QueryFirstOrDefaultAsync<DbPingRow>(
            "SELECT 1 AS Value",
            param: null,
            cancellationToken: cancellationToken);
        return Ok(row);
    }

    public sealed class DbPingRow
    {
        public int Value { get; set; }
    }
}
