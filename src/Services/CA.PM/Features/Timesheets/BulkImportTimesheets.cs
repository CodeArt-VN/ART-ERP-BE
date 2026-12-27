using CA.DAL;

namespace CA.PM.Features.Timesheets;

/// <summary>Bulk import request for timesheet entries.</summary>
public sealed record BulkImportTimesheetsRequest(IReadOnlyList<LogTimesheetRequest> Timesheets);

/// <summary>Raw row model for bulk inserting timesheet records.</summary>
internal sealed class TimesheetBulkRow
{
    public int ProjectId { get; set; }
    public int? TaskId { get; set; }
    public int StaffId { get; set; }
    public DateTime WorkDate { get; set; }
    public decimal Hours { get; set; }
    public string? Remark { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime ModifiedDate { get; set; }
}

public static class BulkImportTimesheets
{
    /// <summary>Maximum number of rows allowed per bulk import request.</summary>
    public const int MaxRows = 5000;

    /// <summary>Validates a bulk import timesheet request.</summary>
    public static string? Validate(BulkImportTimesheetsRequest request, DateOnly today)
    {
        if (request.Timesheets is null || request.Timesheets.Count == 0) return "Timesheets is required.";
        if (request.Timesheets.Count > MaxRows) return $"Timesheets max count is {MaxRows}.";
        for (var i = 0; i < request.Timesheets.Count; i++)
        {
            var error = LogTimesheet.Validate(request.Timesheets[i], today);
            if (error is not null) return $"Timesheets[{i}]: {error}";
        }

        return null;
    }

    /// <summary>Registers the bulk import timesheet endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/PM/Timesheets/bulk", Handle).RequireAuthorization();
        ep.WithOpenApi();
    }

    /// <summary>Handles bulk import of multiple timesheet entries in a single request.</summary>
    private static async Task<IResult> Handle(
        BulkImportTimesheetsRequest request,
        IDataAccess db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var error = Validate(request, DateOnly.FromDateTime(DateTime.UtcNow));
        if (error is not null) return Results.BadRequest(new { error });

        var user = http.User.Identity?.Name ?? "system";
        var now = DateTime.UtcNow;
        var rows = request.Timesheets.Select(item => new TimesheetBulkRow
        {
            ProjectId = item.ProjectId,
            TaskId = item.TaskId,
            StaffId = item.StaffId,
            WorkDate = item.WorkDate.ToDateTime(TimeOnly.MinValue),
            Hours = item.Hours,
            Remark = string.IsNullOrWhiteSpace(item.Remark) ? null : item.Remark.Trim(),
            CreatedBy = user,
            CreatedDate = now,
            ModifiedBy = user,
            ModifiedDate = now
        }).ToList();

        var inserted = await db.BulkInsertAsync(
            "pm.Timesheet",
            rows,
            columns: ["ProjectId", "TaskId", "StaffId", "WorkDate", "Hours", "Remark", "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate"],
            cancellationToken: cancellationToken);

        return Results.Ok(new { inserted });
    }
}
