using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Views;

public static class ListViews
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/v1/PM/View", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListViews(PmHttp.Query(http.Request)));
}
