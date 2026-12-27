using System.Text;
using System.Text.Json;
using CA.DAL;

namespace CA.PM.Data;

public sealed partial class PMData
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PMData(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    private async Task<T> UseDb<T>(Func<IDataAccess, Task<T>> work)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IDataAccess>();
        return await work(db).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<TaskDto>> ListTasks(Dictionary<string, string> query)
        => UseDb(db => ListTasks(db, query));

    public Task<TaskDto?> GetTask(int id)
        => UseDb(db => GetTask(db, id));

    public Task<IReadOnlyList<TaskDto>> GetAllTasksInProject(int parentId)
        => UseDb(db => GetAllTasksInProject(db, parentId));

    public Task<TaskDto?> CreateTask(JsonElement item, string user)
        => UseDb(db => CreateTask(db, item, user));

    public Task<bool> UpdateTask(int id, JsonElement item, string user)
        => UseDb(db => UpdateTask(db, id, item, user));

    public Task<bool> DeleteTasks(string ids, string user)
        => UseDb(db => SoftDelete(db, "dbo.tbl_PM_Task", ids, user));

    public Task<bool> SetTaskDisabled(string ids, bool disabled, string user)
        => UseDb(db => SetDisabled(db, "dbo.tbl_PM_Task", ids, disabled, user));

    public Task<bool> PutSort(IReadOnlyList<SortItem> items, string user)
        => UseDb(db => PutSort(db, items, user));

    private const string TaskSelect = """
        SELECT t.IDBranch, t.IDOpportunity, t.IDLead, t.IDSpace, t.IDProject, t.IDOwner, t.IDParent, t.Id,
               t.Code, t.Name, t.Type, t.SubType, t.Status, t.Remark, t.Sort, t.StartDate, t.EndDate,
               t.PredictedClosingDate, t.Duration, t.ExpectedRevenue, t.BudgetedCost, t.ActualCost, t.ActualRevenue,
               t.IsDisabled, t.IsDeleted, t.CreatedBy, t.ModifiedBy, t.CreatedDate, t.ModifiedDate,
               t.StartDatePlan, t.EndDatePlan, t.DurationPlan, t.Deadline, t.Progress, t.IsOpen, t.Priority,
               t.IsUnscheduled, t.IsSplited, t.IDLinkedDocument, t.DocumentType,
               s.Id AS StaffJoinId, s.Code AS StaffCode, s.FullName AS StaffFullName, s.Email AS StaffEmail
        FROM dbo.tbl_PM_Task t
        LEFT JOIN dbo.tbl_HRM_Staff s ON s.Id = t.IDOwner AND s.IsDeleted = 0
        """;

    private async Task<IReadOnlyList<TaskDto>> ListTasks(IDataAccess db, Dictionary<string, string> query)
    {
        var where = new StringBuilder(" WHERE 1=1 ");
        var args = new Dictionary<string, object?>();
        ApplyTaskFilters(query, where, args);

        if (query.ContainsKey("AllParent") || query.ContainsKey("AllChildren") || query.ContainsKey("AllChildren"))
        {
            var matched = await db.QueryAsync<int>($"SELECT t.Id FROM dbo.tbl_PM_Task t {where}", args);
            var tree = await LoadTree(db, query);
            var ids = new HashSet<int>(matched);
            foreach (var id in matched)
            {
                if (query.ContainsKey("AllParent"))
                {
                    foreach (var p in FindParents(tree, id))
                    {
                        ids.Add(p);
                    }
                }

                if (query.ContainsKey("AllChildren"))
                {
                    foreach (var c in FindChildren(tree, id))
                    {
                        ids.Add(c);
                    }
                }
            }

            if (query.TryGetValue("Id", out var rootRaw) && QueryMap.ParseIds(rootRaw) is { Count: > 0 } roots)
            {
                var scope = Subtree(tree, roots[0]);
                ids.RemoveWhere(id => !scope.Contains(id));
            }

            where.Clear();
            where.Append(" WHERE t.Id IN @Ids ");
            args.Clear();
            args["Ids"] = ids.Count == 0 ? new[] { -1 } : ids.ToArray();
            if (!QueryMap.IncludeDeleted(query))
            {
                where.Append(" AND t.IsDeleted = 0 ");
            }
        }

        var sql = $"""
            {TaskSelect}
            {where}
            ORDER BY CASE WHEN t.Sort IS NULL THEN 1 ELSE 0 END, t.Sort, t.Id
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY
            """;
        args["Skip"] = QueryMap.Skip(query);
        args["Take"] = QueryMap.Take(query);
        var rows = await db.QueryAsync<TaskRow>(sql, args);
        return rows.Select(r => r.ToDto()).ToArray();
    }

    private static void ApplyTaskFilters(Dictionary<string, string> query, StringBuilder where, Dictionary<string, object?> args)
    {
        if (!QueryMap.IncludeDeleted(query))
        {
            where.Append(" AND t.IsDeleted = 0 ");
        }

        var disabled = QueryMap.Flag(query, "IsDisabled");
        if (disabled is bool d)
        {
            where.Append(" AND t.IsDisabled = @IsDisabled ");
            args["IsDisabled"] = d;
        }
        else if (!query.TryGetValue("IsDisabled", out var skipped) || !string.Equals(skipped, "skipped", StringComparison.OrdinalIgnoreCase))
        {
            where.Append(" AND t.IsDisabled = 0 ");
        }

        if (query.TryGetValue("Keyword", out var keyword) && !string.IsNullOrWhiteSpace(keyword))
        {
            where.Append(" AND (t.Name LIKE @Keyword OR t.Code LIKE @Keyword) ");
            args["Keyword"] = "%" + keyword + "%";
        }

        AddIntFilter(query, "IDBranch", "t.IDBranch", where, args);
        AddIntFilter(query, "IDSpace", "t.IDSpace", where, args);
        AddIntFilter(query, "IDProject", "t.IDProject", where, args);
        AddIntFilter(query, "IDParent", "t.IDParent", where, args);
        AddIntFilter(query, "IDOwner", "t.IDOwner", where, args);
        AddIntFilter(query, "Id", "t.Id", where, args);
        AddStringIn(query, "Type_in", "Type", "t.Type", where, args);
        AddStringIn(query, "SubType_in", "SubType", "t.SubType", where, args);
        if (query.TryGetValue("Status", out var status) && !string.IsNullOrWhiteSpace(status))
        {
            var list = QueryMap.ParseStrings(status);
            if (list.Count > 0)
            {
                where.Append(" AND t.Status IN @Status ");
                args["Status"] = list;
            }
        }
    }

    private static void AddIntFilter(Dictionary<string, string> query, string key, string column, StringBuilder where, Dictionary<string, object?> args)
    {
        if (!query.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var ids = QueryMap.ParseIds(raw);
        if (ids.Count == 0)
        {
            return;
        }

        where.Append($" AND {column} IN @{key} ");
        args[key] = ids;
    }

    private static void AddStringIn(Dictionary<string, string> query, string inKey, string eqKey, string column, StringBuilder where, Dictionary<string, object?> args)
    {
        if (query.TryGetValue(inKey, out var raw) && !string.IsNullOrWhiteSpace(raw))
        {
            var list = QueryMap.ParseStrings(raw);
            if (list.Count > 0)
            {
                where.Append($" AND {column} IN @{inKey} ");
                args[inKey] = list;
            }

            return;
        }

        if (query.TryGetValue(eqKey, out var eq) && !string.IsNullOrWhiteSpace(eq))
        {
            where.Append($" AND {column} = @{eqKey} ");
            args[eqKey] = eq;
        }
    }

    private async Task<TaskDto?> GetTask(IDataAccess db, int id)
    {
        var row = await db.QueryFirstOrDefaultAsync<TaskRow>(TaskSelect + " WHERE t.Id = @Id;", new { Id = id });
        return row?.ToDto();
    }

    private async Task<IReadOnlyList<TaskDto>> GetAllTasksInProject(IDataAccess db, int parentId)
    {
        var rows = await db.QueryAsync<TaskRow>(TaskSelect + " WHERE t.IsDeleted = 0;");
        var byParent = rows.ToLookup(r => r.IDParent);
        var result = new List<TaskDto>();
        var seen = new HashSet<int>();
        var queue = new Queue<int>();
        queue.Enqueue(parentId);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var row in rows.Where(r => r.Id == current || r.IDParent == current))
            {
                if (!seen.Add(row.Id))
                {
                    continue;
                }

                result.Add(row.ToDto());
                queue.Enqueue(row.Id);
            }
        }

        return result;
    }

    private async Task<TaskDto?> CreateTask(IDataAccess db, JsonElement item, string user)
    {
        var now = DateTime.Now;
        var start = JsonPatch.Date(item, "StartDate") ?? now;
        var startPlan = JsonPatch.Date(item, "StartDatePlan") ?? start;
        var id = await db.ExecuteScalarAsync<int>("""
            INSERT INTO dbo.tbl_PM_Task
            (IDBranch, IDOpportunity, IDLead, IDSpace, IDProject, IDOwner, IDParent, Code, Name, Type, SubType, Status, Remark, Sort,
             StartDate, EndDate, PredictedClosingDate, Duration, ExpectedRevenue, BudgetedCost, ActualCost, ActualRevenue,
             IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, StartDatePlan, EndDatePlan, DurationPlan,
             Deadline, Progress, IsOpen, Priority, IsUnscheduled, IsSplited, IDLinkedDocument, DocumentType)
            OUTPUT INSERTED.Id
            VALUES
            (@IDBranch, @IDOpportunity, @IDLead, @IDSpace, @IDProject, @IDOwner, @IDParent, @Code, @Name, @Type, @SubType, @Status, @Remark, @Sort,
             @StartDate, @EndDate, @PredictedClosingDate, @Duration, @ExpectedRevenue, @BudgetedCost, @ActualCost, @ActualRevenue,
             0, 0, @User, @User, @Now, @Now, @StartDatePlan, @EndDatePlan, @DurationPlan,
             @Deadline, @Progress, @IsOpen, @Priority, @IsUnscheduled, @IsSplited, @IDLinkedDocument, @DocumentType);
            """, new
        {
            IDBranch = JsonPatch.Int(item, "IDBranch") ?? 1,
            IDOpportunity = JsonPatch.Int(item, "IDOpportunity"),
            IDLead = JsonPatch.Int(item, "IDLead"),
            IDSpace = JsonPatch.Int(item, "IDSpace"),
            IDProject = JsonPatch.Int(item, "IDProject"),
            IDOwner = JsonPatch.Int(item, "IDOwner"),
            IDParent = JsonPatch.Int(item, "IDParent"),
            Code = JsonPatch.Str(item, "Code"),
            Name = JsonPatch.Str(item, "Name"),
            Type = JsonPatch.Str(item, "Type") ?? "Task",
            SubType = JsonPatch.Str(item, "SubType"),
            Status = JsonPatch.Str(item, "Status") ?? "Open",
            Remark = JsonPatch.Str(item, "Remark"),
            Sort = JsonPatch.Int(item, "Sort"),
            StartDate = start,
            EndDate = JsonPatch.Date(item, "EndDate"),
            PredictedClosingDate = JsonPatch.Date(item, "PredictedClosingDate"),
            Duration = JsonPatch.Dec(item, "Duration"),
            ExpectedRevenue = JsonPatch.Dec(item, "ExpectedRevenue") ?? 0,
            BudgetedCost = JsonPatch.Dec(item, "BudgetedCost") ?? 0,
            ActualCost = JsonPatch.Dec(item, "ActualCost") ?? 0,
            ActualRevenue = JsonPatch.Dec(item, "ActualRevenue") ?? 0,
            User = user,
            Now = now,
            StartDatePlan = startPlan,
            EndDatePlan = JsonPatch.Date(item, "EndDatePlan") ?? startPlan.AddDays(5),
            DurationPlan = JsonPatch.Dec(item, "DurationPlan"),
            Deadline = JsonPatch.Date(item, "Deadline") ?? JsonPatch.Date(item, "EndDatePlan") ?? startPlan.AddDays(5),
            Progress = JsonPatch.Dec(item, "Progress"),
            IsOpen = JsonPatch.Bool(item, "IsOpen") ?? true,
            Priority = JsonPatch.Int(item, "Priority"),
            IsUnscheduled = JsonPatch.Bool(item, "IsUnscheduled") ?? false,
            IsSplited = JsonPatch.Bool(item, "IsSplited") ?? false,
            IDLinkedDocument = JsonPatch.Int(item, "IDLinkedDocument"),
            DocumentType = JsonPatch.Str(item, "DocumentType")
        });

        await RollupAncestors(db, id, user);
        return await GetTask(db, id);
    }

    private async Task<bool> UpdateTask(IDataAccess db, int id, JsonElement item, string user)
    {
        var existing = await db.QueryFirstOrDefaultAsync<TaskRow>("SELECT * FROM dbo.tbl_PM_Task WHERE Id = @Id;", new { Id = id });
        if (existing is null)
        {
            return false;
        }

        var sets = new List<string>();
        var args = new Dictionary<string, object?> { ["Id"] = id, ["User"] = user, ["Now"] = DateTime.Now };
        void Set(string column, object? value)
        {
            sets.Add($"{column} = @{column}");
            args[column] = value;
        }

        if (JsonPatch.Has(item, "IDBranch") && JsonPatch.Int(item, "IDBranch") is int branch) Set("IDBranch", branch);
        if (JsonPatch.Has(item, "IDOpportunity")) Set("IDOpportunity", JsonPatch.Int(item, "IDOpportunity"));
        if (JsonPatch.Has(item, "IDLead")) Set("IDLead", JsonPatch.Int(item, "IDLead"));
        if (JsonPatch.Has(item, "IDSpace")) Set("IDSpace", JsonPatch.Int(item, "IDSpace"));
        if (JsonPatch.Has(item, "IDProject")) Set("IDProject", JsonPatch.Int(item, "IDProject"));
        if (JsonPatch.Has(item, "IDOwner")) Set("IDOwner", JsonPatch.Int(item, "IDOwner"));
        if (JsonPatch.Has(item, "IDParent")) Set("IDParent", JsonPatch.Int(item, "IDParent"));
        if (JsonPatch.Has(item, "Code")) Set("Code", JsonPatch.Str(item, "Code"));
        if (JsonPatch.Has(item, "Name")) Set("Name", JsonPatch.Str(item, "Name"));
        if (JsonPatch.Has(item, "Type")) Set("Type", JsonPatch.Str(item, "Type"));
        if (JsonPatch.Has(item, "SubType")) Set("SubType", JsonPatch.Str(item, "SubType"));
        if (JsonPatch.Has(item, "Status")) Set("Status", JsonPatch.Str(item, "Status"));
        if (JsonPatch.Has(item, "Remark")) Set("Remark", JsonPatch.Str(item, "Remark"));
        if (JsonPatch.Has(item, "Sort")) Set("Sort", JsonPatch.Int(item, "Sort"));
        if (JsonPatch.Has(item, "StartDate") && JsonPatch.Date(item, "StartDate") is DateTime start) Set("StartDate", start);
        if (JsonPatch.Has(item, "EndDate")) Set("EndDate", JsonPatch.Date(item, "EndDate"));
        if (JsonPatch.Has(item, "PredictedClosingDate")) Set("PredictedClosingDate", JsonPatch.Date(item, "PredictedClosingDate"));
        if (JsonPatch.Has(item, "Duration")) Set("Duration", JsonPatch.Dec(item, "Duration"));
        if (JsonPatch.Has(item, "ExpectedRevenue") && JsonPatch.Dec(item, "ExpectedRevenue") is decimal er) Set("ExpectedRevenue", er);
        if (JsonPatch.Has(item, "BudgetedCost") && JsonPatch.Dec(item, "BudgetedCost") is decimal bc) Set("BudgetedCost", bc);
        if (JsonPatch.Has(item, "ActualCost") && JsonPatch.Dec(item, "ActualCost") is decimal ac) Set("ActualCost", ac);
        if (JsonPatch.Has(item, "ActualRevenue") && JsonPatch.Dec(item, "ActualRevenue") is decimal ar) Set("ActualRevenue", ar);
        if (JsonPatch.Has(item, "StartDatePlan") && JsonPatch.Date(item, "StartDatePlan") is DateTime sp) Set("StartDatePlan", sp);
        if (JsonPatch.Has(item, "EndDatePlan")) Set("EndDatePlan", JsonPatch.Date(item, "EndDatePlan"));
        if (JsonPatch.Has(item, "DurationPlan")) Set("DurationPlan", JsonPatch.Dec(item, "DurationPlan"));
        if (JsonPatch.Has(item, "Deadline")) Set("Deadline", JsonPatch.Date(item, "Deadline"));
        if (JsonPatch.Has(item, "Progress")) Set("Progress", JsonPatch.Dec(item, "Progress"));
        if (JsonPatch.Has(item, "IsOpen")) Set("IsOpen", JsonPatch.Bool(item, "IsOpen"));
        if (JsonPatch.Has(item, "Priority")) Set("Priority", JsonPatch.Int(item, "Priority"));
        if (JsonPatch.Has(item, "IsUnscheduled") && JsonPatch.Bool(item, "IsUnscheduled") is bool uns) Set("IsUnscheduled", uns);
        if (JsonPatch.Has(item, "IsSplited") && JsonPatch.Bool(item, "IsSplited") is bool spl) Set("IsSplited", spl);
        if (JsonPatch.Has(item, "IDLinkedDocument")) Set("IDLinkedDocument", JsonPatch.Int(item, "IDLinkedDocument"));
        if (JsonPatch.Has(item, "DocumentType")) Set("DocumentType", JsonPatch.Str(item, "DocumentType"));

        sets.Add("ModifiedBy = @User");
        sets.Add("ModifiedDate = @Now");
        await db.ExecuteAsync($"UPDATE dbo.tbl_PM_Task SET {string.Join(", ", sets)} WHERE Id = @Id;", args);
        await RollupAncestors(db, id, user);
        return true;
    }

    private async Task<bool> PutSort(IDataAccess db, IReadOnlyList<SortItem> items, string user)
    {
        foreach (var item in items)
        {
            await db.ExecuteAsync(
                "UPDATE dbo.tbl_PM_Task SET Sort = @Sort, ModifiedBy = @User, ModifiedDate = @Now WHERE Id = @Id AND IsDeleted = 0;",
                new { item.Id, item.Sort, User = user, Now = DateTime.Now });
        }

        return true;
    }

    private async Task<List<TreeItem>> LoadTree(IDataAccess db, Dictionary<string, string> query)
    {
        var sql = "SELECT Id, IDParent FROM dbo.tbl_PM_Task WHERE IsDeleted = 0";
        if (QueryMap.Flag(query, "IsDisabled") is not true)
        {
            sql += " AND IsDisabled = 0";
        }

        var rows = await db.QueryAsync<TreeItem>(sql);
        return rows.ToList();
    }

    private static List<int> FindParents(List<TreeItem> all, int id)
    {
        var ids = new List<int>();
        var item = all.FirstOrDefault(d => d.Id == id);
        if (item?.IDParent is int parent && parent != id && all.Any(d => d.Id == parent))
        {
            ids.Add(parent);
            ids.AddRange(FindParents(all, parent));
        }

        return ids;
    }

    private static List<int> FindChildren(List<TreeItem> all, int id)
    {
        var ids = new List<int>();
        foreach (var child in all.Where(d => d.IDParent == id && d.Id != id).Select(d => d.Id))
        {
            ids.Add(child);
            ids.AddRange(FindChildren(all, child));
        }

        return ids;
    }

    private static HashSet<int> Subtree(List<TreeItem> all, int rootId)
    {
        var ids = new HashSet<int> { rootId };
        foreach (var child in FindChildren(all, rootId))
        {
            ids.Add(child);
        }

        return ids;
    }

    private async Task RollupAncestors(IDataAccess db, int taskId, string user)
    {
        var task = await db.QueryFirstOrDefaultAsync<TaskRow>("SELECT Id, IDParent, IDSpace, Status FROM dbo.tbl_PM_Task WHERE Id = @Id;", new { Id = taskId });
        var parentId = task?.IDParent;
        var visited = new HashSet<int>();
        while (parentId is int pid && pid > 0 && visited.Add(pid))
        {
            var parent = await db.QueryFirstOrDefaultAsync<TaskRow>(
                "SELECT Id, IDParent, IDSpace, Status FROM dbo.tbl_PM_Task WHERE Id = @Id AND IsDeleted = 0;",
                new { Id = pid });
            if (parent is null)
            {
                break;
            }

            var statuses = await db.QueryAsync<SpaceStatusDto>(
                "SELECT Code, Type, Sort FROM dbo.tbl_PM_SpaceStatus WHERE IsDeleted = 0 AND IDSpace = @IDSpace ORDER BY Sort;",
                new { IDSpace = parent.IDSpace ?? task!.IDSpace });
            var children = await db.QueryAsync<string>(
                "SELECT Status FROM dbo.tbl_PM_Task WHERE IsDeleted = 0 AND IDParent = @Id;",
                new { parent.Id });
            var allDone = children.Count > 0 && children.All(st => IsDoneLike(st, statuses));
            var next = ComputeParentStatus(parent.Status, allDone, statuses);
            if (next is not null)
            {
                await db.ExecuteAsync(
                    "UPDATE dbo.tbl_PM_Task SET Status = @Status, IsOpen = @IsOpen, ModifiedBy = @User, ModifiedDate = @Now WHERE Id = @Id;",
                    new { Status = next, IsOpen = !IsDoneLike(next, statuses), User = user, Now = DateTime.Now, parent.Id });
            }

            parentId = parent.IDParent;
        }
    }

    private static bool IsDoneLike(string? status, IReadOnlyList<SpaceStatusDto> space)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return false;
        }

        var match = space.FirstOrDefault(s => string.Equals(s.Code, status, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return string.Equals(match.Type, "Done", StringComparison.OrdinalIgnoreCase)
                || string.Equals(match.Type, "Closed", StringComparison.OrdinalIgnoreCase);
        }

        return status is "Done" or "Closed" or "Completed";
    }

    private static string? ComputeParentStatus(string current, bool allDone, IReadOnlyList<SpaceStatusDto> space)
    {
        if (allDone)
        {
            return IsDoneLike(current, space) ? null : ResolveDone(space);
        }

        return IsDoneLike(current, space) ? ResolveActive(space) : null;
    }

    private static string ResolveDone(IReadOnlyList<SpaceStatusDto> space)
        => space.Where(s => string.Equals(s.Type, "Done", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Sort ?? int.MaxValue).FirstOrDefault()?.Code
           ?? space.Where(s => string.Equals(s.Type, "Closed", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Sort ?? int.MaxValue).FirstOrDefault()?.Code
           ?? "Done";

    private static string ResolveActive(IReadOnlyList<SpaceStatusDto> space)
        => space.Where(s => string.Equals(s.Type, "Active", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Sort ?? int.MaxValue).FirstOrDefault()?.Code
           ?? "Open";

    private static async Task<bool> SoftDelete(IDataAccess db, string table, string ids, string user)
    {
        var list = QueryMap.ParseIds(ids);
        if (list.Count == 0)
        {
            return false;
        }

        var n = await db.ExecuteAsync(
            $"UPDATE {table} SET IsDeleted = 1, ModifiedBy = @User, ModifiedDate = @Now WHERE Id IN @Ids;",
            new { User = user, Now = DateTime.Now, Ids = list });
        return n > 0;
    }

    private static async Task<bool> SetDisabled(IDataAccess db, string table, string ids, bool disabled, string user)
    {
        var list = QueryMap.ParseIds(ids);
        if (list.Count == 0)
        {
            return false;
        }

        var n = await db.ExecuteAsync(
            $"UPDATE {table} SET IsDisabled = @Disabled, ModifiedBy = @User, ModifiedDate = @Now WHERE Id IN @Ids;",
            new { Disabled = disabled, User = user, Now = DateTime.Now, Ids = list });
        return n > 0;
    }
}
