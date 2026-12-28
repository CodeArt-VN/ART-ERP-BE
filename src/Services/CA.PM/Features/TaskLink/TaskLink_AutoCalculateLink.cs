using System.Text.Json;
using CA.DAL;

namespace CA.PM.Features.TaskLink;

/// <summary>Custom action: auto-calculate link dependencies.</summary>
public static class TaskLink_AutoCalculateLink
{
    /// <summary>Maps POST /api/v1/PM/TaskLink/AutoCalculateLink.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/PM/TaskLink/AutoCalculateLink", async (IDataAccess db, HttpContext http, CancellationToken ct) =>
        {
            using var reader = new StreamReader(http.Request.Body);
            var json = await reader.ReadToEndAsync(ct);
            var doc = JsonDocument.Parse(json);
            var taskId = doc.RootElement.GetProperty("taskId").GetInt32();

            await BS_TaskLink.AutoCalculateLink(taskId, db, ct);
            return Results.Ok(new { message = "Auto-calculate completed." });
        })
        .RequireAuthorization();
}
