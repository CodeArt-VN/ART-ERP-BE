using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.SpaceStatus;

public static class GetSpaceStatus
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/v1/PM/SpaceStatus/{id:int}", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(int id, PMData data)
    {
        var item = await data.GetSpaceStatus(id);
        return item is null ? (IResult)Results.NotFound() : Results.Ok(item);
    }
}
