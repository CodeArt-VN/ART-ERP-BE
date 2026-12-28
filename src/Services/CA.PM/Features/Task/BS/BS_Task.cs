using CA.DAL;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.Task;

/// <summary>Business rules for tasks.</summary>
public static partial class BS_Task
{
    /// <summary>CRUD hooks for tasks.</summary>
    public static readonly CrudHooks<TaskDto> Hooks = new()
    {
        List = GetCustom,
        BeforeSave = BeforeSave,
        Validate = Validate,
        AfterSave = AfterSave,
        AllowAggregate = true,
        AllowIncludeDeleted = true
    };

    /// <summary>
    /// Lists tasks with tree expansion. <c>_AdvanceConfig</c> adds the parents of matches inside the subtree of <c>Id</c>.
    /// <c>AllParent</c> and <c>AllChildren</c> add relatives; <c>NoNested</c> drops the matches and their descendants.
    /// </summary>
    /// <param name="list">List context.</param>
    /// <returns>Matching tasks.</returns>
    public static async Task<IReadOnlyList<TaskDto>> GetCustom(CrudListContext<TaskDto> list)
    {
        var query = list.Context.Query;
        var advanced = HttpMethods.IsGet(list.Context.Http.Request.Method)
            && query.TryGetValue("_AdvanceConfig", out var config) && !string.IsNullOrWhiteSpace(config);
        var allParent = Flag(query, "AllParent");
        var allChildren = Flag(query, "AllChildren");
        if (!advanced && !allParent && !allChildren) return await list.ListAsync();

        var match = list.Query;
        var rootId = 0;
        if (advanced && query.TryGetValue(nameof(TaskDto.Id), out var rawId))
        {
            var first = rawId.Replace("[", "").Replace("]", "").Split(',')[0];
            if (int.TryParse(first, out var parsed) && parsed > 0) rootId = parsed;

            var withoutId = query.Where(p => !p.Key.Equals(nameof(TaskDto.Id), StringComparison.OrdinalIgnoreCase))
                .ToDictionary(p => p.Key, p => p.Value);
            match = LegacyQuery.Parse<TaskDto>(withoutId, list.AllowIncludeDeleted);
        }

        var matched = await list.SelectAsync<int>(match, nameof(TaskDto.Id));
        if (matched.Count == 0) return [];

        var disabled = query.TryGetValue(nameof(TaskDto.IsDisabled), out var rawDisabled)
            && (rawDisabled.Equals("skipped", StringComparison.OrdinalIgnoreCase) || (bool.TryParse(rawDisabled, out var d) && d));
        var tree = new TaskTree(await list.SelectAsync<TaskNode>(
            new QueryRequest { IncludeDisabled = disabled }, nameof(TaskDto.Id), nameof(TaskDto.IDParent)));

        var ids = new HashSet<int>(matched);
        if (advanced)
        {
            tree.AddParents(matched, ids);
            if (rootId > 0) ids.IntersectWith(tree.Subtree(rootId));
        }
        else
        {
            if (allParent) tree.AddParents(matched, ids);
            if (allChildren) tree.AddChildren(matched, ids);
            if (Flag(query, "NoNested"))
            {
                var excluded = new HashSet<int>(matched);
                tree.AddChildren(matched, excluded);
                ids.ExceptWith(excluded);
            }
        }

        if (ids.Count == 0) return [];

        var deleted = query.TryGetValue(nameof(TaskDto.IsDeleted), out var rawDeleted)
            && (rawDeleted.Equals("skipped", StringComparison.OrdinalIgnoreCase) || (bool.TryParse(rawDeleted, out var x) && x));
        return await list.ListAsync(new QueryRequest
        {
            OrderBy = list.Query.OrderBy,
            SortBy = list.Query.SortBy,
            Skip = list.Query.Skip,
            Take = list.Query.Take,
            IncludeDisabled = true,
            IncludeDeleted = deleted
        }, new CrudScope().In(nameof(TaskDto.Id), ids));
    }

    private static bool Flag(IReadOnlyDictionary<string, string> query, string key)
        => query.TryGetValue(key, out var value) && !value.Equals("false", StringComparison.OrdinalIgnoreCase) && value != "0";

    /// <summary>Validates a task before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<TaskDto> save)
    {
        if ((save.IsCreate || save.Changes.Has(nameof(TaskDto.IDBranch))) && save.Item.IDBranch <= 0)
        {
            return "IDBranch must be positive.";
        }

        if (!save.IsCreate && save.Item.IDParent == save.Item.Id)
        {
            return "A task cannot be its own parent.";
        }

        return null;
    }

    /// <summary>Fills defaults for new tasks.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<TaskDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var task = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(TaskDto.Type))) task.Type = "Task";
        if (!changes.Has(nameof(TaskDto.Status))) task.Status = "Open";
        if (!changes.Has(nameof(TaskDto.StartDate))) task.StartDate = DateTime.Now;
        if (!changes.Has(nameof(TaskDto.StartDatePlan))) task.StartDatePlan = task.StartDate;
        if (!changes.Has(nameof(TaskDto.EndDatePlan))) task.EndDatePlan = task.StartDatePlan.AddDays(5);
        if (!changes.Has(nameof(TaskDto.Deadline))) task.Deadline = task.EndDatePlan ?? task.StartDatePlan.AddDays(5);
        if (!changes.Has(nameof(TaskDto.IsOpen))) task.IsOpen = true;
        return AsyncTask.CompletedTask;
    }

    /// <summary>Rolls the status of ancestor tasks up after a save.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A task that completes when the rollup finishes.</returns>
    public static async AsyncTask AfterSave(CrudSaveContext<TaskDto> save)
    {
        if (!save.IsCreate && !save.Changes.Has(nameof(TaskDto.Status)) && !save.Changes.Has(nameof(TaskDto.IDParent))) return;

        var db = save.Context.Db;
        var ct = save.Context.CancellationToken;
        var parentId = save.Item.IDParent;
        var visited = new HashSet<int>();
        while (parentId is int id && id > 0 && visited.Add(id))
        {
            var parent = await db.GetByIdAsync<TaskDto>(id, cancellationToken: ct);
            if (parent is null) break;

            var statuses = await db.QueryAsync<SpaceStatus>(
                "SELECT Code, Type, Sort FROM dbo.tbl_PM_SpaceStatus WHERE IsDeleted = 0 AND IDSpace = @IDSpace ORDER BY Sort",
                new { IDSpace = parent.IDSpace ?? save.Item.IDSpace }, ct);
            var children = await db.QueryAsync<string>(
                "SELECT Status FROM dbo.tbl_PM_Task WHERE IsDeleted = 0 AND IDParent = @Id", new { Id = id }, ct);

            var allDone = children.Count > 0 && children.All(s => IsDone(s, statuses));
            var parentDone = IsDone(parent.Status, statuses);
            string? next = allDone
                ? parentDone ? null : First(statuses, "Done") ?? First(statuses, "Closed") ?? "Done"
                : parentDone ? First(statuses, "Active") ?? "Open" : null;

            if (next is not null)
            {
                await db.ExecuteAsync(
                    "UPDATE dbo.tbl_PM_Task SET Status = @Status, IsOpen = @IsOpen, ModifiedBy = @User, ModifiedDate = @Now WHERE Id = @Id",
                    new { Status = next, IsOpen = !IsDone(next, statuses), save.Context.User, Now = DateTime.Now, Id = id }, ct);
            }

            parentId = parent.IDParent;
        }
    }

    private static bool IsDone(string? status, IReadOnlyList<SpaceStatus> statuses)
    {
        if (string.IsNullOrWhiteSpace(status)) return false;
        var match = statuses.FirstOrDefault(s => string.Equals(s.Code, status, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return string.Equals(match.Type, "Done", StringComparison.OrdinalIgnoreCase)
                || string.Equals(match.Type, "Closed", StringComparison.OrdinalIgnoreCase);
        }

        return status is "Done" or "Closed" or "Completed";
    }

    private static string? First(IReadOnlyList<SpaceStatus> statuses, string type)
        => statuses.Where(s => string.Equals(s.Type, type, StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Sort ?? int.MaxValue)
            .FirstOrDefault()?.Code;

    private sealed class TaskNode
    {
        public int Id { get; set; }
        public int? IDParent { get; set; }
    }

    private sealed class TaskTree
    {
        private readonly Dictionary<int, int?> _parents;
        private readonly Dictionary<int, List<int>> _children = [];

        public TaskTree(IReadOnlyList<TaskNode> nodes)
        {
            _parents = nodes.ToDictionary(n => n.Id, n => n.IDParent);
            foreach (var node in nodes)
            {
                if (node.IDParent is not int parent || parent == node.Id) continue;
                if (!_children.TryGetValue(parent, out var list)) _children[parent] = list = [];
                list.Add(node.Id);
            }
        }

        public void AddParents(IEnumerable<int> from, HashSet<int> into)
        {
            var visited = new HashSet<int>();
            foreach (var start in from)
            {
                var current = start;
                while (_parents.TryGetValue(current, out var parent) && parent is int id
                    && id != current && _parents.ContainsKey(id) && visited.Add(id))
                {
                    into.Add(id);
                    current = id;
                }
            }
        }

        public void AddChildren(IEnumerable<int> from, HashSet<int> into)
        {
            var visited = new HashSet<int>();
            var stack = new Stack<int>(from);
            while (stack.Count > 0)
            {
                if (!_children.TryGetValue(stack.Pop(), out var children)) continue;
                foreach (var child in children)
                {
                    if (!visited.Add(child)) continue;
                    into.Add(child);
                    stack.Push(child);
                }
            }
        }

        public HashSet<int> Subtree(int rootId)
        {
            var ids = new HashSet<int> { rootId };
            AddChildren([rootId], ids);
            return ids;
        }
    }

    private sealed class SpaceStatus
    {
        public string? Code { get; set; }
        public string? Type { get; set; }
        public int? Sort { get; set; }
    }
}
