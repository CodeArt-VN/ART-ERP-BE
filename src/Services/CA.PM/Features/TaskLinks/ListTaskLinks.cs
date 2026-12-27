using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.TaskLinks;

public static class ListTaskLinks
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/v1/PM/TaskLink", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListLinks(PmHttp.Query(http.Request)));
}
