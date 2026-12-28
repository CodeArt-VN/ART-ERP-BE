using CA.DAL;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.TaskLink;

/// <summary>Business rules for task links.</summary>
public static partial class BS_TaskLink
{
    /// <summary>Auto-calculates link dependencies for a task.</summary>
    /// <param name="taskId">Task Id to calculate links for.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A completed task.</returns>
    public static async AsyncTask AutoCalculateLink(int taskId, IDataAccess db, CancellationToken ct)
    {
        var links = await db.QueryAsync<TaskLinkDto>(
            "SELECT Id, Type, Source, Target FROM dbo.tbl_PM_TaskLink WHERE IsDeleted = 0 AND (Source = @Id OR Target = @Id)",
            new { Id = taskId }, ct);

        // Placeholder: auto-calculate logic can be extended here
    }
}
