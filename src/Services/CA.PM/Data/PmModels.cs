namespace CA.PM.Data;

public sealed class StaffDto
{
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? FullName { get; set; }
    public string? Email { get; set; }
}

public sealed class TaskDto
{
    public int IDBranch { get; set; }
    public int? IDOpportunity { get; set; }
    public int? IDLead { get; set; }
    public int? IDSpace { get; set; }
    public int? IDProject { get; set; }
    public int? IDOwner { get; set; }
    public StaffDto? _Staff { get; set; }
    public int? IDParent { get; set; }
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string Type { get; set; } = "Task";
    public string? SubType { get; set; }
    public string Status { get; set; } = "Open";
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? PredictedClosingDate { get; set; }
    public decimal? Duration { get; set; }
    public decimal ExpectedRevenue { get; set; }
    public decimal BudgetedCost { get; set; }
    public decimal ActualCost { get; set; }
    public decimal ActualRevenue { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
    public DateTime StartDatePlan { get; set; }
    public DateTime? EndDatePlan { get; set; }
    public decimal? DurationPlan { get; set; }
    public DateTime? Deadline { get; set; }
    public decimal? Progress { get; set; }
    public bool? IsOpen { get; set; }
    public int? Priority { get; set; }
    public bool IsUnscheduled { get; set; }
    public bool IsSplited { get; set; }
    public int? IDLinkedDocument { get; set; }
    public string? DocumentType { get; set; }
}

public sealed class TaskRow
{
    public int IDBranch { get; set; }
    public int? IDOpportunity { get; set; }
    public int? IDLead { get; set; }
    public int? IDSpace { get; set; }
    public int? IDProject { get; set; }
    public int? IDOwner { get; set; }
    public int? IDParent { get; set; }
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string Type { get; set; } = "Task";
    public string? SubType { get; set; }
    public string Status { get; set; } = "Open";
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? PredictedClosingDate { get; set; }
    public decimal? Duration { get; set; }
    public decimal ExpectedRevenue { get; set; }
    public decimal BudgetedCost { get; set; }
    public decimal ActualCost { get; set; }
    public decimal ActualRevenue { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
    public DateTime StartDatePlan { get; set; }
    public DateTime? EndDatePlan { get; set; }
    public decimal? DurationPlan { get; set; }
    public DateTime? Deadline { get; set; }
    public decimal? Progress { get; set; }
    public bool? IsOpen { get; set; }
    public int? Priority { get; set; }
    public bool IsUnscheduled { get; set; }
    public bool IsSplited { get; set; }
    public int? IDLinkedDocument { get; set; }
    public string? DocumentType { get; set; }
    public int? StaffJoinId { get; set; }
    public string? StaffCode { get; set; }
    public string? StaffFullName { get; set; }
    public string? StaffEmail { get; set; }

    public TaskDto ToDto() => new()
    {
        IDBranch = IDBranch,
        IDOpportunity = IDOpportunity,
        IDLead = IDLead,
        IDSpace = IDSpace,
        IDProject = IDProject,
        IDOwner = IDOwner,
        IDParent = IDParent,
        Id = Id,
        Code = Code,
        Name = Name,
        Type = Type,
        SubType = SubType,
        Status = Status,
        Remark = Remark,
        Sort = Sort,
        StartDate = StartDate,
        EndDate = EndDate,
        PredictedClosingDate = PredictedClosingDate,
        Duration = Duration,
        ExpectedRevenue = ExpectedRevenue,
        BudgetedCost = BudgetedCost,
        ActualCost = ActualCost,
        ActualRevenue = ActualRevenue,
        IsDisabled = IsDisabled,
        IsDeleted = IsDeleted,
        CreatedBy = CreatedBy,
        ModifiedBy = ModifiedBy,
        CreatedDate = CreatedDate,
        ModifiedDate = ModifiedDate,
        StartDatePlan = StartDatePlan,
        EndDatePlan = EndDatePlan,
        DurationPlan = DurationPlan,
        Deadline = Deadline,
        Progress = Progress,
        IsOpen = IsOpen,
        Priority = Priority,
        IsUnscheduled = IsUnscheduled,
        IsSplited = IsSplited,
        IDLinkedDocument = IDLinkedDocument,
        DocumentType = DocumentType,
        _Staff = StaffJoinId is int sid
            ? new StaffDto { Id = sid, Code = StaffCode, FullName = StaffFullName, Email = StaffEmail }
            : null
    };
}

public sealed class SpaceStatusDto
{
    public int? IDSpace { get; set; }
    public int? IDProject { get; set; }
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
}

public sealed class SpaceDto
{
    public int? IDBrannch { get; set; }
    public int? IDWorkspace { get; set; }
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public bool IsPrivate { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
    public string? ViewConfig { get; set; }
    public List<SpaceStatusDto>? SpaceStatus { get; set; }
}

public sealed class WorkspaceDto
{
    public int IDBranch { get; set; }
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
}

public sealed class ViewDto
{
    public int? IDProject { get; set; }
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Type { get; set; }
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public bool IsPrivate { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
    public string? ViewConfig { get; set; }
}

public sealed class TaskLinkDto
{
    public int Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public int Source { get; set; }
    public int Target { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
    public List<TaskLinkDto>? LinksUpdate { get; set; }
    public List<int>? LinksDelete { get; set; }
}

public sealed class TaskAssignmentDto
{
    public int IDTask { get; set; }
    public int IDPerson { get; set; }
    public int Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
}

public sealed class ProjectPeopleDto
{
    public int IDProject { get; set; }
    public int? IDStaff { get; set; }
    public int? IDContact { get; set; }
    public int Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? ShortName { get; set; }
    public string? Avatar { get; set; }
    public string? Remark { get; set; }
    public int? Sort { get; set; }
    public bool IsDisabled { get; set; }
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }
    public string? Role { get; set; }
    public decimal? Rate { get; set; }
}

public sealed class SortItem
{
    public int Id { get; set; }
    public int Sort { get; set; }
}

public sealed class TreeItem
{
    public int Id { get; set; }
    public int? IDParent { get; set; }
}
