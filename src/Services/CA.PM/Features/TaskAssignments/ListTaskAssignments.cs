using CA.DAL;
using System.Text.Json;
using CA.PM.Data;

namespace CA.PM.Features.TaskAssignments;

public static class ListTaskAssignments
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/v1/PM/TaskAssignment", Handle).RequireAuthorization();

    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListAssignments(PmHttp.Query(http.Request)));
}
