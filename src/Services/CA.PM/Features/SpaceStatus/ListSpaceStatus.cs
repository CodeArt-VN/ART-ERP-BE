using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.SpaceStatus;

public static class ListSpaceStatus
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/PM/SpaceStatus", Handle).RequireAuthorization();
        app.MapGet("/api/v1/PM/SpaceStatus/Search", HandleSearch).RequireAuthorization();
    }

    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListSpaceStatus(PmHttp.Query(http.Request)));
    private static async Task<IResult> HandleSearch(PMData data, HttpContext http) => Results.Ok(await data.ListSpaceStatus(PmHttp.Query(http.Request)));
}
