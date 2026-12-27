using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.ProjectPeople;

public static class ListProjectPeople
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/v1/PM/ProjectPeople", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListPeople(PmHttp.Query(http.Request)));
}
