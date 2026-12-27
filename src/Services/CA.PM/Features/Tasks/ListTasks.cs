using CA.DAL;
using CA.PM.Data;

namespace CA.PM.Features.Tasks;

public static class ListTasks
{
    /// <summary>Registers list/search task endpoints.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/PM/Task", Handle).RequireAuthorization();
        app.MapGet("/api/v1/PM/Task/Search", HandleSearch).RequireAuthorization();
    }

    /// <summary>List tasks with optional filters.</summary>
    private static async Task<IResult> Handle(PMData data, HttpContext http) => Results.Ok(await data.ListTasks(PmHttp.Query(http.Request)));

    /// <summary>Search tasks by keyword.</summary>
    private static async Task<IResult> HandleSearch(PMData data, HttpContext http) => Results.Ok(await data.ListTasks(PmHttp.Query(http.Request)));
}
