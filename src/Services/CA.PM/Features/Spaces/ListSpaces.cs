using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Spaces;

public static class ListSpaces
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/PM/Space", Handle).RequireAuthorization();
        app.MapGet("/api/v1/PM/Space/Search", HandleSearch).RequireAuthorization();
    }

    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListSpaces(PmHttp.Query(http.Request)));
    private static async Task<IResult> HandleSearch(PMData data, HttpContext http) => Results.Ok(await data.ListSpaces(PmHttp.Query(http.Request)));
}
