using CA.DAL;
using CA.PM.Data;

namespace CA.PM.Features.Tasks;

public static class DeleteTasks
{
    /// <summary>Registers soft delete tasks endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapDelete("/api/v1/PM/Task/{ids}", Handle).RequireAuthorization();
    }

    /// <summary>Soft delete multiple tasks by ID list.</summary>
    /// <param name="ids">Comma-separated task IDs.</param>
    /// <response code="204">Tasks deleted successfully.</response>
    /// <response code="409">Conflict — invalid state.</response>
    private static async Task<IResult> Handle(string ids, PMData data, HttpContext http)
    {
        var user = PmHttp.UserName(http);
        var ok = await data.DeleteTasks(ids, user);
        return ok ? Results.NoContent() : (IResult)Results.Conflict();
    }
}
