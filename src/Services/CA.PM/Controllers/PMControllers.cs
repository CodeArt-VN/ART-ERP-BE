using System.Text.Json;
using CA.PM.Data;
using Microsoft.AspNetCore.Mvc;

namespace CA.PM.Controllers;

internal static class PmHttp
{
    public static string UserName(HttpContext http)
        => http.User.Identity?.Name ?? "system";

    public static Dictionary<string, string> Query(HttpRequest request) => QueryMap.From(request);
}

/// <summary>Provides task management operations in the Project Management system.</summary>
/// <remarks>Supports CRUD, search, sort, enable/disable and soft delete for tasks.</remarks>
[ApiController]
[Route("api/v1/PM/Task")]
public sealed class PM_TaskController : ControllerBase
{
    private readonly PMData _data;
    public PM_TaskController(PMData data) => _data = data;

    /// <summary>List tasks with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListTasks(PmHttp.Query(Request)));

    /// <summary>Search tasks by keyword.</summary>
    [HttpGet("Search")]
    public async Task<IActionResult> Search() => Ok(await _data.ListTasks(PmHttp.Query(Request)));

    /// <summary>Get all tasks belonging to a specific project.</summary>
    [HttpGet("getAllTaskInProject/{id:int}")]
    public async Task<IActionResult> GetAllTaskInProject(int id) => Ok(await _data.GetAllTasksInProject(id));

    /// <summary>Update task sort order.</summary>
    [HttpPut("putSort")]
    public async Task<IActionResult> PutSort([FromBody] List<SortItem> items)
        => Ok(await _data.PutSort(items ?? [], PmHttp.UserName(HttpContext)));

    /// <summary>Get a single task by ID.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var item = await _data.GetTask(id);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Update an existing task.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
        => await _data.UpdateTask(id, item, PmHttp.UserName(HttpContext)) ? NoContent() : NotFound();

    /// <summary>Disable a task.</summary>
    [HttpPut("Disable/{id}")]
    public async Task<IActionResult> Disable(string id)
        => await _data.SetTaskDisabled(id, true, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();

    /// <summary>Enable a previously disabled task.</summary>
    [HttpPut("Enable/{id}")]
    public async Task<IActionResult> Enable(string id)
        => await _data.SetTaskDisabled(id, false, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();

    /// <summary>Create a new task.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var created = await _data.CreateTask(item, PmHttp.UserName(HttpContext));
        return created is null ? Conflict() : Created($"api/v1/PM/Task/{created.Id}", created);
    }

    /// <summary>Soft delete multiple tasks by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteTasks(ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}

/// <summary>Provides space management operations in the Project Management system.</summary>
/// <remarks>Supports CRUD, search, enable/disable and soft delete for spaces.</remarks>
[ApiController]
[Route("api/v1/PM/Space")]
public sealed class PM_SpaceController : ControllerBase
{
    private readonly PMData _data;
    public PM_SpaceController(PMData data) => _data = data;

    /// <summary>List spaces with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListSpaces(PmHttp.Query(Request)));

    /// <summary>Search spaces by keyword.</summary>
    [HttpGet("Search")]
    public async Task<IActionResult> Search() => Ok(await _data.ListSpaces(PmHttp.Query(Request)));

    /// <summary>Get a single space by ID.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var item = await _data.GetSpace(id);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Save or update a space.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
    {
        var saved = await _data.SaveSpace(item, PmHttp.UserName(HttpContext));
        return saved is null ? NotFound() : Ok(saved);
    }

    /// <summary>Create a new space.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var saved = await _data.SaveSpace(item, PmHttp.UserName(HttpContext));
        return saved is null ? Conflict() : Ok(saved);
    }

    /// <summary>Disable a space.</summary>
    [HttpPut("Disable/{id}")]
    public async Task<IActionResult> Disable(string id)
        => await _data.DisableResource("dbo.tbl_PM_Space", id, true, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();

    /// <summary>Enable a previously disabled space.</summary>
    [HttpPut("Enable/{id}")]
    public async Task<IActionResult> Enable(string id)
        => await _data.DisableResource("dbo.tbl_PM_Space", id, false, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();

    /// <summary>Soft delete multiple spaces by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteResource("dbo.tbl_PM_Space", ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}

/// <summary>Provides space status management in the Project Management system.</summary>
/// <remarks>Supports CRUD, search and soft delete for space statuses (e.g. Active, Completed).</remarks>
[ApiController]
[Route("api/v1/PM/SpaceStatus")]
public sealed class PM_SpaceStatusController : ControllerBase
{
    private readonly PMData _data;
    public PM_SpaceStatusController(PMData data) => _data = data;

    /// <summary>List space statuses with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListSpaceStatus(PmHttp.Query(Request)));

    /// <summary>Search space statuses by keyword.</summary>
    [HttpGet("Search")]
    public async Task<IActionResult> Search() => Ok(await _data.ListSpaceStatus(PmHttp.Query(Request)));

    /// <summary>Get a single space status by ID.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var item = await _data.GetSpaceStatus(id);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Update an existing space status.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
        => await _data.SaveSpaceStatus(item, PmHttp.UserName(HttpContext), id) is null ? NotFound() : NoContent();

    /// <summary>Create a new space status.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var created = await _data.SaveSpaceStatus(item, PmHttp.UserName(HttpContext));
        return created is null ? Conflict() : Created($"api/v1/PM/SpaceStatus/{created.Id}", created);
    }

    /// <summary>Soft delete multiple space statuses by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteResource("dbo.tbl_PM_SpaceStatus", ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}

/// <summary>Provides custom view management in the Project Management system.</summary>
/// <remarks>Supports CRUD and soft delete for user-defined views (column layout, filters).</remarks>
[ApiController]
[Route("api/v1/PM/View")]
public sealed class PM_ViewController : ControllerBase
{
    private readonly PMData _data;
    public PM_ViewController(PMData data) => _data = data;

    /// <summary>List views with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListViews(PmHttp.Query(Request)));

    /// <summary>Get a single view by ID.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var item = await _data.GetView(id);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Update an existing view.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
        => await _data.SaveView(item, PmHttp.UserName(HttpContext), id) is null ? NotFound() : NoContent();

    /// <summary>Create a new custom view.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var created = await _data.SaveView(item, PmHttp.UserName(HttpContext));
        return created is null ? Conflict() : Created($"api/v1/PM/View/{created.Id}", created);
    }

    /// <summary>Soft delete multiple views by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteResource("dbo.tbl_PM_View", ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}

/// <summary>Provides task link management in the Project Management system.</summary>
/// <remarks>Supports CRUD, soft delete and auto-calculation of task dependencies (e.g. FS, SS).</remarks>
[ApiController]
[Route("api/v1/PM/TaskLink")]
public sealed class PM_TaskLinkController : ControllerBase
{
    private readonly PMData _data;
    public PM_TaskLinkController(PMData data) => _data = data;

    /// <summary>List task links with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListLinks(PmHttp.Query(Request)));

    /// <summary>Get a single task link by ID.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var item = await _data.GetLink(id);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Auto-calculate task links based on project configuration.</summary>
    [HttpPost("AutoCalculateLink")]
    public async Task<IActionResult> AutoCalculateLink([FromBody] JsonElement item)
    {
        await _data.AutoCalculateLink(item, PmHttp.UserName(HttpContext));
        return Ok();
    }

    /// <summary>Update an existing task link.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
        => await _data.SaveLink(item, PmHttp.UserName(HttpContext), id) is null ? NotFound() : NoContent();

    /// <summary>Create a new task link.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var created = await _data.SaveLink(item, PmHttp.UserName(HttpContext));
        return created is null ? Conflict() : Created($"api/v1/PM/TaskLink/{created.Id}", created);
    }

    /// <summary>Soft delete multiple task links by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteResource("dbo.tbl_PM_TaskLink", ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}

/// <summary>Provides task assignment management in the Project Management system.</summary>
/// <remarks>Supports CRUD and soft delete for task-to-person assignments.</remarks>
[ApiController]
[Route("api/v1/PM/TaskAssignment")]
public sealed class PM_TaskAssignmentController : ControllerBase
{
    private readonly PMData _data;
    public PM_TaskAssignmentController(PMData data) => _data = data;

    /// <summary>List task assignments with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListAssignments(PmHttp.Query(Request)));

    /// <summary>Create a new task assignment.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var created = await _data.SaveAssignment(item, PmHttp.UserName(HttpContext));
        return created is null ? Conflict() : Created($"api/v1/PM/TaskAssignment/{created.Id}", created);
    }

    /// <summary>Update an existing task assignment.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
        => await _data.SaveAssignment(item, PmHttp.UserName(HttpContext), id) is null ? NotFound() : NoContent();

    /// <summary>Soft delete multiple task assignments by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteResource("dbo.tbl_PM_TaskAssignment", ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}

/// <summary>Provides project team member management in the Project Management system.</summary>
/// <remarks>Supports CRUD and soft delete for people associated with a project.</remarks>
[ApiController]
[Route("api/v1/PM/ProjectPeople")]
public sealed class PM_ProjectPeopleController : ControllerBase
{
    private readonly PMData _data;
    public PM_ProjectPeopleController(PMData data) => _data = data;

    /// <summary>List project team members with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListPeople(PmHttp.Query(Request)));

    /// <summary>Add a new team member to a project.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var created = await _data.SavePeople(item, PmHttp.UserName(HttpContext));
        return created is null ? Conflict() : Created($"api/v1/PM/ProjectPeople/{created.Id}", created);
    }

    /// <summary>Update an existing project team member record.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
        => await _data.SavePeople(item, PmHttp.UserName(HttpContext), id) is null ? NotFound() : NoContent();

    /// <summary>Soft delete multiple project team member records by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteResource("dbo.tbl_PM_ProjectPeople", ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}

/// <summary>Provides workspace management in the Project Management system.</summary>
/// <remarks>Supports CRUD and soft delete for workspaces that group spaces together.</remarks>
[ApiController]
[Route("api/v1/PM/Workspace")]
public sealed class PM_WorkspaceController : ControllerBase
{
    private readonly PMData _data;
    public PM_WorkspaceController(PMData data) => _data = data;

    /// <summary>List workspaces with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await _data.ListWorkspaces(PmHttp.Query(Request)));

    /// <summary>Get a single workspace by ID.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var item = await _data.GetWorkspace(id);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Create a new workspace.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] JsonElement item)
    {
        var saved = await _data.SaveWorkspace(item, PmHttp.UserName(HttpContext));
        return saved is null ? Conflict() : Ok(saved);
    }

    /// <summary>Update an existing workspace.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Put(int id, [FromBody] JsonElement item)
        => await _data.SaveWorkspace(item, PmHttp.UserName(HttpContext)) is null ? NotFound() : NoContent();

    /// <summary>Soft delete multiple workspaces by ID list.</summary>
    [HttpDelete("{ids}")]
    public async Task<IActionResult> Delete(string ids)
        => await _data.DeleteResource("dbo.tbl_PM_Workspace", ids, PmHttp.UserName(HttpContext)) ? NoContent() : Conflict();
}
