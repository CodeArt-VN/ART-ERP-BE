using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.TaskLinks;

public static class AutoCalculateLink
{
    public static void Map(IEndpointRouteBuilder app) => app.MapPost("/api/v1/PM/TaskLink/AutoCalculateLink", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(JsonElement item, PMData data, HttpContext http)
    {
        await data.AutoCalculateLink(item, PmHttp.UserName(http));
        return Results.Ok();
    }
}
