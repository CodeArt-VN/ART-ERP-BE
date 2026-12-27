using CA.DAL;
using CA.PM.Data;

namespace CA.PM.Features.Tasks;

public static class GetTask
{
    /// <summary>Registers get task by ID endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/PM/Task/{id:int}", Handle).RequireAuthorization();
    }

    /// <summary>Get a single task by ID.</summary>
    /// <param name="id">Task ID.</param>
    /// <response code="200">Task found.</response>
    /// <response code="404">Task not found.</response>
    private static async Task<IResult> Handle(int id, PMData data)
    {
        var item = await data.GetTask(id);
        return item is null ? (IResult)Results.NotFound() : Results.Ok(item);
    }
}
