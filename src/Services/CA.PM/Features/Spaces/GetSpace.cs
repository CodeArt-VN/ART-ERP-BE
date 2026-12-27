using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Spaces;

public static class GetSpace
{
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/PM/Space/{id:int}", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(int id, PMData data)
    {
        var item = await data.GetSpace(id);
        return item is null ? (IResult)Results.NotFound() : Results.Ok(item);
    }
}
