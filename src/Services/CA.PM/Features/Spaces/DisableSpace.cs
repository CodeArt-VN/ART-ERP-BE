using CA.DAL;
using CA.PM.Data;

namespace CA.PM.Features.Spaces;

public static class DisableSpace
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/PM/Space/Disable/{id}", Handle).RequireAuthorization();
        app.MapPut("/api/v1/PM/Space/Enable/{id}", HandleEnable).RequireAuthorization();
    }

    private static async Task<IResult> Handle(string id, PMData data, HttpContext http)
        => (await data.DisableResource("dbo.tbl_PM_Space", id, true, PmHttp.UserName(http))
            ? Results.NoContent() : (IResult)Results.Conflict());

    private static async Task<IResult> HandleEnable(string id, PMData data, HttpContext http)
        => (await data.DisableResource("dbo.tbl_PM_Space", id, false, PmHttp.UserName(http))
            ? Results.NoContent() : (IResult)Results.Conflict());
}
