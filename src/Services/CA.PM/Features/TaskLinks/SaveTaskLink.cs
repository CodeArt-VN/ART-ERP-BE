using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.TaskLinks;

public static class SaveTaskLink
{
    /// <summary>Registers save/update/create/delete task link endpoints.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/PM/TaskLink/{id:int}", HandleUpdate).RequireAuthorization();
        app.MapPost("/api/v1/PM/TaskLink", HandleCreate).RequireAuthorization();
        app.MapDelete("/api/v1/PM/TaskLink/{ids}", HandleDelete).RequireAuthorization();
    }

    private static async Task<IResult> HandleUpdate(int id, JsonElement item, PMData data, HttpContext http)
    {
        var saved = await data.SaveLink(item, PmHttp.UserName(http), id);
        return saved is null ? (IResult)Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> HandleCreate(JsonElement item, PMData data, HttpContext http)
    {
        var created = await data.SaveLink(item, PmHttp.UserName(http));
        return created is null ? (IResult)Results.Conflict() : Results.Created($"/api/v1/PM/TaskLink/{created.Id}", created);
    }

    private static async Task<IResult> HandleDelete(string ids, PMData data, HttpContext http)
    {
        var ok = await data.DeleteResource("dbo.tbl_PM_TaskLink", ids, PmHttp.UserName(http));
        return ok ? Results.NoContent() : (IResult)Results.Conflict();
    }
}
