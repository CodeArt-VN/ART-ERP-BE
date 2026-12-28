using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Business rules for tenant client keys.</summary>
public static partial class BS_ClientKey
{
    /// <summary>Issue a new client key for a tenant.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="body">Optional fields; Name labels the key.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Issue(int id, Dictionary<string, object?>? body, ManageData data, HttpContext http)
    {
        var name = body != null && body.TryGetValue("Name", out var n) ? Convert.ToString(n) ?? "Client key" : "Client key";
        return Results.Ok(data.IssueClientKey(id, name, Actor(http)));
    }
}
