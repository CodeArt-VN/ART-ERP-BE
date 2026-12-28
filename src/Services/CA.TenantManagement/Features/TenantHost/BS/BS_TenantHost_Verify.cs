using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Business rules for tenant hosts.</summary>
public static partial class BS_TenantHost
{
    /// <summary>Verify a host for a tenant asynchronously.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="hostId">Host id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="400">Domain not found or verification failed.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static async Task<IResult> Verify(int id, int hostId, ManageData data, HttpContext http)
    {
        try
        {
            return Results.Ok(await data.VerifyHostAsync(id, hostId, Actor(http)));
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { Message = ex.Message });
        }
    }
}
