using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Views;

public static class GetView
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/v1/PM/View/{id:int}", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(int id, PMData data)
    {
        var item = await data.GetView(id);
        return item is null ? (IResult)Results.NotFound() : Results.Ok(item);
    }
}
