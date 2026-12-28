using CA.TenantManagement.Auth;
using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Business rules for tenant client keys.</summary>
public static partial class BS_ClientKey
{
    /// <summary>Revoke a client key for a tenant.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="keyId">Client key id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="refresh">Refresh token store.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Revoke(int id, int keyId, ManageData data, IRefreshTokenStore refresh, HttpContext http)
    {
        data.RevokeClientKey(id, keyId, Actor(http), refresh);
        return Results.Ok(data.ListClientKeys(id));
    }
}
