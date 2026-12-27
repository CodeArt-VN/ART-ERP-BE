using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.TaskAssignments;

public static class SaveTaskAssignment
{
    /// <summary>Registers save/update/create/delete task assignment endpoints.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/PM/TaskAssignment/{id:int}", HandleUpdate).RequireAuthorization();
        app.MapPost("/api/v1/PM/TaskAssignment", HandleCreate).RequireAuthorization();
        app.MapDelete("/api/v1/PM/TaskAssignment/{ids}", HandleDelete).RequireAuthorization();
    }

    private static async Task<IResult> HandleCreate(JsonElement item, PMData data, HttpContext http)
    {
        var created = await data.SaveAssignment(item, PmHttp.UserName(http));
        return created is null ? (IResult)Results.Conflict() : Results.Created($"/api/v1/PM/TaskAssignment/{created.Id}", created);
    }

    private static async Task<IResult> HandleUpdate(int id, JsonElement item, PMData data, HttpContext http)
    {
        var saved = await data.SaveAssignment(item, PmHttp.UserName(http), id);
        return saved is null ? (IResult)Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> HandleDelete(string ids, PMData data, HttpContext http)
    {
        var ok = await data.DeleteResource("dbo.tbl_PM_TaskAssignment", ids, PmHttp.UserName(http));
        return ok ? Results.NoContent() : (IResult)Results.Conflict();
    }
}
