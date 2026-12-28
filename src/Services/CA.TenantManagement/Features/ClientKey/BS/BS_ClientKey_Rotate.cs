using CA.TenantManagement.Auth;
using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Business rules for tenant client keys.</summary>
public static partial class BS_ClientKey
{
    /// <summary>Rotate a client key (generate new secret, revoke old).</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="keyId">Client key id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="refresh">Refresh token store.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Rotate(int id, int keyId, ManageData data, IRefreshTokenStore refresh, HttpContext http)
    {
        return Results.Ok(data.RotateClientKey(id, keyId, Actor(http), refresh));
    }
}
