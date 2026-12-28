namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Business rules for tenant hosts.</summary>
public static partial class BS_TenantHost
{
    /// <summary>Returns the acting client key id.</summary>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>Client key id or "tenant-manage".</returns>
    private static string Actor(HttpContext http) => http.User.FindFirst("client_key_id")?.Value ?? "tenant-manage";

    /// <summary>Runs a host operation and maps validation errors to 400.</summary>
    /// <param name="action">Host operation.</param>
    /// <returns>HTTP result.</returns>
    private static IResult HostResult(Func<Dictionary<string, object?>> action)
    {
        try
        {
            return Results.Ok(action());
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { Message = ex.Message });
        }
    }
}
