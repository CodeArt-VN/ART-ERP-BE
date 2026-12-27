using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Spaces;

public static class SaveSpace
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/PM/Space/{id:int}", HandleUpdate).RequireAuthorization();
        app.MapPost("/api/v1/PM/Space", HandleCreate).RequireAuthorization();
    }

    private static async Task<IResult> HandleUpdate(int id, JsonElement item, PMData data, HttpContext http)
    {
        var saved = await data.SaveSpace(item, PmHttp.UserName(http));
        return saved is null ? (IResult)Results.NotFound() : Results.Ok(saved);
    }

    private static async Task<IResult> HandleCreate(JsonElement item, PMData data, HttpContext http)
    {
        var saved = await data.SaveSpace(item, PmHttp.UserName(http));
        return saved is null ? (IResult)Results.Conflict() : Results.Ok(saved);
    }
}
