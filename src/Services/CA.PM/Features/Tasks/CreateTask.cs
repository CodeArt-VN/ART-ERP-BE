using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Tasks;

public static class CreateTask
{
    /// <summary>Registers create task endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/PM/Task", Handle).RequireAuthorization();
    }

    /// <summary>Create a new task.</summary>
    /// <param name="item">Task data as JSON.</param>
    /// <response code="201">Task created, returns the new task.</response>
    /// <response code="409">Conflict — duplicate or invalid state.</response>
    private static async Task<IResult> Handle(JsonElement item, PMData data, HttpContext http)
    {
        var user = PmHttp.UserName(http);
        var created = await data.CreateTask(item, user);
        return created is null ? (IResult)Results.Conflict() : Results.Created($"/api/v1/PM/Task/{created.Id}", created);
    }
}
