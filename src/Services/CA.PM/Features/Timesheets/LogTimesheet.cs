using CA.DAL;

namespace CA.PM.Features.Timesheets;

/// <summary>Request to log a single timesheet entry.</summary>
/// <param name="ProjectId">ID of the project (required, must be positive).</param>
/// <param name="TaskId">ID of the task (optional, must be positive if provided).</param>
/// <param name="StaffId">ID of the staff member (required, must be positive).</param>
/// <param name="WorkDate">Date of work in ISO-8601 format (cannot be in the future).</param>
/// <param name="Hours">Hours worked (required, must be > 0 and at most 24).</param>
/// <param name="Remark">Optional remark or notes (max 512 characters).</param>
public sealed record LogTimesheetRequest(
    int ProjectId,
    int? TaskId,
    int StaffId,
    DateOnly WorkDate,
    decimal Hours,
    string? Remark);

public static class LogTimesheet
{
    /// <summary>Validates a timesheet log request.</summary>
    public static string? Validate(LogTimesheetRequest request, DateOnly today)
    {
        if (request.ProjectId <= 0) return "ProjectId is required.";
        if (request.StaffId <= 0) return "StaffId is required.";
        if (request.TaskId is <= 0) return "TaskId must be positive when provided.";
        if (request.Hours <= 0 || request.Hours > 24) return "Hours must be greater than 0 and at most 24.";
        if (request.WorkDate > today) return "WorkDate cannot be in the future.";
        if (request.Remark is { Length: > 512 }) return "Remark max length is 512.";
        return null;
    }

    /// <summary>Registers the log timesheet endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/PM/Timesheets", Handle).RequireAuthorization();
        ep.WithOpenApi();
    }

    /// <summary>Handles logging a single timesheet entry for a staff member on a project task.</summary>
    private static async Task<IResult> Handle(
        LogTimesheetRequest request,
        IDataAccess db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var error = Validate(request, DateOnly.FromDateTime(DateTime.UtcNow));
        if (error is not null) return Results.BadRequest(new { error });

        var projectExists = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM pm.Project WHERE Id = @Id) THEN 1 ELSE 0 END;",
            new { Id = request.ProjectId },
            cancellationToken);
        if (projectExists == 0) return Results.BadRequest(new { error = "ProjectId was not found." });

        var user = http.User.Identity?.Name ?? "system";
        var now = DateTime.UtcNow;
        var id = await db.ExecuteScalarAsync<int>(
            """
            INSERT INTO pm.Timesheet
                (ProjectId, TaskId, StaffId, WorkDate, Hours, Remark, CreatedBy, CreatedDate, ModifiedBy, ModifiedDate)
            OUTPUT INSERTED.Id
            VALUES (@ProjectId, @TaskId, @StaffId, @WorkDate, @Hours, @Remark, @User, @Now, @User, @Now);
            """,
            new
            {
                request.ProjectId,
                request.TaskId,
                request.StaffId,
                WorkDate = request.WorkDate.ToDateTime(TimeOnly.MinValue),
                request.Hours,
                Remark = string.IsNullOrWhiteSpace(request.Remark) ? null : request.Remark.Trim(),
                User = user,
                Now = now
            },
            cancellationToken);

        return Results.Created($"/api/v1/PM/Timesheets/{id}", new { Id = id });
    }
}
