using CA.DAL;
using CA.PM.Data;

namespace CA.PM.Features.Tasks;

public static class SetTaskDisabled
{
    /// <summary>Registers disable/enable task endpoints.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/PM/Task/Disable/{id}", HandleDisable).RequireAuthorization();
        app.MapPut("/api/v1/PM/Task/Enable/{id}", HandleEnable).RequireAuthorization();
    }

    /// <summary>Disable a task.</summary>
    private static async Task<IResult> HandleDisable(string id, PMData data, HttpContext http)
    {
        var user = PmHttp.UserName(http);
        var ok = await data.SetTaskDisabled(id, true, user);
        return ok ? Results.NoContent() : (IResult)Results.Conflict();
    }

    /// <summary>Enable a previously disabled task.</summary>
    private static async Task<IResult> HandleEnable(string id, PMData data, HttpContext http)
    {
        var user = PmHttp.UserName(http);
        var ok = await data.SetTaskDisabled(id, false, user);
        return ok ? Results.NoContent() : (IResult)Results.Conflict();
    }
}
