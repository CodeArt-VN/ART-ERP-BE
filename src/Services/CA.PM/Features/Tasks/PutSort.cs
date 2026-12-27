using CA.DAL;
using CA.PM.Data;

namespace CA.PM.Features.Tasks;

public static class PutSort
{
    /// <summary>Registers put sort endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/PM/Task/putSort", Handle).RequireAuthorization();
    }

    /// <summary>Update task sort order.</summary>
    /// <param name="items">List of { Id, Sort } items.</param>
    /// <response code="204">Sort order updated.</response>
    private static async Task<IResult> Handle(List<SortItem> items, PMData data, HttpContext http)
        => Results.Ok(await data.PutSort(items ?? [], PmHttp.UserName(http)));
}
