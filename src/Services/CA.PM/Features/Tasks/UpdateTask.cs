using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Tasks;

public static class UpdateTask
{
    /// <summary>Registers update task endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/PM/Task/{id:int}", Handle).RequireAuthorization();
    }

    /// <summary>Update an existing task.</summary>
    /// <param name="id">Task ID.</param>
    /// <param name="item">Updated task data as JSON.</param>
    /// <response code="204">Task updated successfully.</response>
    /// <response code="404">Task not found.</response>
    private static async Task<IResult> Handle(int id, JsonElement item, PMData data, HttpContext http)
    {
        var user = PmHttp.UserName(http);
        var ok = await data.UpdateTask(id, item, user);
        return ok ? Results.NoContent() : (IResult)Results.NotFound();
    }
}
