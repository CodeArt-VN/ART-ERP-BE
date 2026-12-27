using CA.TenantManagement.Auth;
using CA.TenantManagement.Data;
using Microsoft.AspNetCore.Mvc;

namespace CA.TenantManagement.Controllers;

/// <summary>Provides tenant lifecycle management: CRUD, suspend, hosts, client keys and modules.</summary>
[ApiController]
[Route("api/v1/TENANT/Tenant")]
public sealed class TenantController : ControllerBase
{
    private readonly ManageData _data;
    private readonly IRefreshTokenStore _refresh;

    public TenantController(ManageData data, IRefreshTokenStore refresh)
    {
        _data = data;
        _refresh = refresh;
    }

    /// <summary>List tenants with optional keyword, status and plan filters.</summary>
    [HttpGet]
    public IActionResult List([FromQuery] string? Keyword, [FromQuery] string? Status, [FromQuery] string? Plan)
    {
        return Ok(_data.ListTenants(Keyword, Status, Plan));
    }

    /// <summary>Get a single tenant by ID.</summary>
    [HttpGet("{id:int}")]
    public IActionResult Get(int id)
    {
        var item = _data.GetTenant(id);
        return item == null ? NotFound() : Ok(item);
    }

    /// <summary>Create a new tenant.</summary>
    [HttpPost]
    public IActionResult Create([FromBody] Dictionary<string, object?> body)
    {
        return Ok(_data.SaveTenant(body, Actor()));
    }

    /// <summary>Update an existing tenant by ID.</summary>
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] Dictionary<string, object?> body)
    {
        body["Id"] = id;
        return Ok(_data.SaveTenant(body, Actor()));
    }

    /// <summary>Save (create or update) a tenant by ID.</summary>
    [HttpPost("{id:int}")]
    public IActionResult Save(int id, [FromBody] Dictionary<string, object?> body)
    {
        body["Id"] = id;
        return Ok(_data.SaveTenant(body, Actor()));
    }

    /// <summary>Suspend a tenant (deactivate).</summary>
    [HttpPost("{id:int}/Suspend")]
    public IActionResult Suspend(int id)
    {
        _data.SuspendTenant(id, Actor());
        return Ok(_data.GetTenant(id));
    }

    /// <summary>Add a new host to a tenant.</summary>
    [HttpPost("{id:int}/Host")]
    public IActionResult AddHost(int id, [FromBody] Dictionary<string, object?> body)
    {
        return HostResult(() => _data.AddHost(id, body, Actor()));
    }

    /// <summary>Set a host as the primary host for a tenant.</summary>
    [HttpPost("{id:int}/Host/{hostId:int}/Primary")]
    public IActionResult PrimaryHost(int id, int hostId)
    {
        return HostResult(() => _data.SetPrimaryHost(id, hostId, Actor()));
    }

    /// <summary>Verify a host for a tenant asynchronously.</summary>
    [HttpPost("{id:int}/Host/{hostId:int}/Verify")]
    public async Task<IActionResult> VerifyHost(int id, int hostId)
    {
        try
        {
            return Ok(await _data.VerifyHostAsync(id, hostId, Actor()));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }

    /// <summary>Remove a host from a tenant.</summary>
    [HttpPost("{id:int}/Host/{hostId:int}/Remove")]
    public IActionResult RemoveHost(int id, int hostId)
    {
        return HostResult(() => _data.RemoveHost(id, hostId, Actor()));
    }

    /// <summary>Set the complete list of modules for a tenant (replaces existing).</summary>
    [HttpPut("{id:int}/Modules")]
    public IActionResult Modules(int id, [FromBody] List<Dictionary<string, object?>> modules)
    {
        _data.SetTenantModules(id, modules, Actor());
        return Ok(_data.GetTenant(id));
    }

    /// <summary>List all client keys for a tenant.</summary>
    [HttpGet("{id:int}/ClientKey")]
    public IActionResult Keys(int id) => Ok(_data.ListClientKeys(id));

    /// <summary>Issue a new client key for a tenant.</summary>
    [HttpPost("{id:int}/ClientKey")]
    public IActionResult Issue(int id, [FromBody] Dictionary<string, object?>? body)
    {
        var name = body != null && body.TryGetValue("Name", out var n) ? Convert.ToString(n) ?? "Client key" : "Client key";
        return Ok(_data.IssueClientKey(id, name, Actor()));
    }

    /// <summary>Revoke a client key for a tenant.</summary>
    [HttpPost("{id:int}/ClientKey/{keyId:int}/Revoke")]
    public IActionResult Revoke(int id, int keyId)
    {
        _data.RevokeClientKey(id, keyId, Actor(), _refresh);
        return Ok(_data.ListClientKeys(id));
    }

    /// <summary>Rotate a client key (generate new secret, revoke old).</summary>
    [HttpPost("{id:int}/ClientKey/{keyId:int}/Rotate")]
    public IActionResult Rotate(int id, int keyId)
    {
        return Ok(_data.RotateClientKey(id, keyId, Actor(), _refresh));
    }

    private string Actor() => User.FindFirst("client_key_id")?.Value ?? "tenant-manage";

    private IActionResult HostResult(Func<Dictionary<string, object?>> action)
    {
        try
        {
            return Ok(action());
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }
}

/// <summary>Provides subscription plan management: CRUD, modules and limits.</summary>
[ApiController]
[Route("api/v1/TENANT/SubscriptionPlan")]
public sealed class SubscriptionPlanController : ControllerBase
{
    private readonly ManageData _data;

    public SubscriptionPlanController(ManageData data)
    {
        _data = data;
    }

    /// <summary>List all subscription plans.</summary>
    [HttpGet]
    public IActionResult List() => Ok(_data.ListPlans());

    /// <summary>Get a single subscription plan by ID.</summary>
    [HttpGet("{id:int}")]
    public IActionResult Get(int id)
    {
        var item = _data.GetPlan(id);
        return item == null ? NotFound() : Ok(item);
    }

    /// <summary>Create a new subscription plan.</summary>
    [HttpPost]
    public IActionResult Create([FromBody] Dictionary<string, object?> body) => Ok(_data.SavePlan(body));

    /// <summary>Update an existing subscription plan by ID.</summary>
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] Dictionary<string, object?> body)
    {
        body["Id"] = id;
        return Ok(_data.SavePlan(body));
    }

    /// <summary>Save (create or update) a subscription plan by ID.</summary>
    [HttpPost("{id:int}")]
    public IActionResult Save(int id, [FromBody] Dictionary<string, object?> body)
    {
        body["Id"] = id;
        return Ok(_data.SavePlan(body));
    }

    /// <summary>Set the complete list of modules for a plan (replaces existing).</summary>
    [HttpPut("{id:int}/Modules")]
    public IActionResult Modules(int id, [FromBody] List<int> moduleIds)
    {
        _data.SavePlanModules(id, moduleIds);
        return Ok(_data.GetPlan(id));
    }

    /// <summary>Set the complete list of limits for a plan (replaces existing).</summary>
    [HttpPut("{id:int}/Limits")]
    public IActionResult Limits(int id, [FromBody] List<Dictionary<string, object?>> limits)
    {
        _data.SavePlanLimits(id, limits);
        return Ok(_data.GetPlan(id));
    }
}

/// <summary>Provides module catalog listing for tenant management.</summary>
[ApiController]
[Route("api/v1/TENANT/Module")]
public sealed class ModuleController : ControllerBase
{
    private readonly ManageData _data;

    public ModuleController(ManageData data)
    {
        _data = data;
    }

    /// <summary>List all available modules in the catalog.</summary>
    [HttpGet]
    public IActionResult List() => Ok(_data.ListModules());
}
