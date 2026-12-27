using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.Workspaces;

public static class ListWorkspaces
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/v1/PM/Workspace", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListWorkspaces(PmHttp.Query(http.Request)));
}
