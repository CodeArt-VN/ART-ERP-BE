using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Workspaces;

public static class SaveWorkspace
{
    /// <summary>Registers save/update/create/delete workspace endpoints.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/PM/Workspace", HandleCreate).RequireAuthorization();
        app.MapPut("/api/v1/PM/Workspace/{id:int}", HandleUpdate).RequireAuthorization();
        app.MapDelete("/api/v1/PM/Workspace/{ids}", HandleDelete).RequireAuthorization();
    }

    private static async Task<IResult> HandleCreate(JsonElement item, PMData data, HttpContext http)
    {
        var saved = await data.SaveWorkspace(item, PmHttp.UserName(http));
        return saved is null ? (IResult)Results.Conflict() : Results.Ok(saved);
    }

    private static async Task<IResult> HandleUpdate(int id, JsonElement item, PMData data, HttpContext http)
    {
        var saved = await data.SaveWorkspace(item, PmHttp.UserName(http));
        return saved is null ? (IResult)Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> HandleDelete(string ids, PMData data, HttpContext http)
    {
        var ok = await data.DeleteResource("dbo.tbl_PM_Workspace", ids, PmHttp.UserName(http));
        return ok ? Results.NoContent() : (IResult)Results.Conflict();
    }
}
