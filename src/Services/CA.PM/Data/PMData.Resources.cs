using System.Text;
using System.Text.Json;
using CA.DAL;

namespace CA.PM.Data;

public sealed partial class PMData
{
    public Task<IReadOnlyList<SpaceDto>> ListSpaces(Dictionary<string, string> query)
        => UseDb(db => ListSimple<SpaceDto>(db, "dbo.tbl_PM_Space",
            "IDBrannch, IDWorkspace, Id, Code, Name, Icon, Color, Remark, Sort, IsPrivate, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, ViewConfig",
            query, "IDWorkspace"));

    public Task<SpaceDto?> GetSpace(int id) => UseDb(db => GetSpace(db, id));

    public Task<SpaceDto?> SaveSpace(JsonElement item, string user) => UseDb(db => SaveSpace(db, item, user));

    public Task<IReadOnlyList<WorkspaceDto>> ListWorkspaces(Dictionary<string, string> query)
        => UseDb(db => ListSimple<WorkspaceDto>(db, "dbo.tbl_PM_Workspace",
            "IDBranch, Id, Code, Name, Icon, Color, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate",
            query, "IDBranch"));

    public Task<WorkspaceDto?> GetWorkspace(int id)
        => UseDb(async db => (await db.QueryFirstOrDefaultAsync<WorkspaceDto>(
            "SELECT IDBranch, Id, Code, Name, Icon, Color, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate FROM dbo.tbl_PM_Workspace WHERE Id = @Id;",
            new { Id = id })));

    public Task<WorkspaceDto?> SaveWorkspace(JsonElement item, string user) => UseDb(db => SaveWorkspace(db, item, user));

    public Task<IReadOnlyList<SpaceStatusDto>> ListSpaceStatus(Dictionary<string, string> query)
        => UseDb(db => ListSimple<SpaceStatusDto>(db, "dbo.tbl_PM_SpaceStatus",
            "IDSpace, IDProject, Id, Code, Name, Type, Icon, Color, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate",
            query, "IDSpace", "IDProject"));

    public Task<SpaceStatusDto?> GetSpaceStatus(int id)
        => UseDb(db => db.QueryFirstOrDefaultAsync<SpaceStatusDto>(
            "SELECT IDSpace, IDProject, Id, Code, Name, Type, Icon, Color, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate FROM dbo.tbl_PM_SpaceStatus WHERE Id = @Id;",
            new { Id = id }));

    public Task<SpaceStatusDto?> SaveSpaceStatus(JsonElement item, string user, int? id = null)
        => UseDb(db => SaveSpaceStatus(db, item, user, id));

    public Task<IReadOnlyList<ViewDto>> ListViews(Dictionary<string, string> query)
        => UseDb(db => ListSimple<ViewDto>(db, "dbo.tbl_PM_View",
            "IDProject, Id, Code, Name, Type, Icon, Color, Remark, Sort, IsPrivate, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, ViewConfig",
            query, "IDProject"));

    public Task<ViewDto?> GetView(int id)
        => UseDb(db => db.QueryFirstOrDefaultAsync<ViewDto>(
            "SELECT IDProject, Id, Code, Name, Type, Icon, Color, Remark, Sort, IsPrivate, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, ViewConfig FROM dbo.tbl_PM_View WHERE Id = @Id;",
            new { Id = id }));

    public Task<ViewDto?> SaveView(JsonElement item, string user, int? id = null) => UseDb(db => SaveView(db, item, user, id));

    public Task<IReadOnlyList<TaskLinkDto>> ListLinks(Dictionary<string, string> query) => UseDb(db => ListLinks(db, query));

    public Task<TaskLinkDto?> GetLink(int id)
        => UseDb(db => db.QueryFirstOrDefaultAsync<TaskLinkDto>(
            "SELECT Id, Type, Source, Target, Code, Name, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate FROM dbo.tbl_PM_TaskLink WHERE Id = @Id;",
            new { Id = id }));

    public Task<TaskLinkDto?> SaveLink(JsonElement item, string user, int? id = null) => UseDb(db => SaveLink(db, item, user, id));

    public Task AutoCalculateLink(JsonElement item, string user) => UseDb(async db =>
    {
        foreach (var link in JsonPatch.Array(item, "LinksUpdate"))
        {
            var id = JsonPatch.Int(link, "Id") ?? 0;
            if (id > 0)
            {
                await SaveLink(db, link, user, id);
            }
        }

        var deletes = JsonPatch.IntArray(item, "LinksDelete");
        if (deletes.Count > 0)
        {
            await db.ExecuteAsync(
                "UPDATE dbo.tbl_PM_TaskLink SET IsDeleted = 1, ModifiedBy = @User, ModifiedDate = @Now WHERE Id IN @Ids;",
                new { User = user, Now = DateTime.Now, Ids = deletes });
        }

        return true;
    });

    public Task<IReadOnlyList<TaskAssignmentDto>> ListAssignments(Dictionary<string, string> query)
        => UseDb(db => ListSimple<TaskAssignmentDto>(db, "dbo.tbl_PM_TaskAssignment",
            "IDTask, IDPerson, Id, Type, Code, Name, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate",
            query, "IDTask", "IDPerson"));

    public Task<TaskAssignmentDto?> SaveAssignment(JsonElement item, string user, int? id = null)
        => UseDb(db => SaveAssignment(db, item, user, id));

    public Task<IReadOnlyList<ProjectPeopleDto>> ListPeople(Dictionary<string, string> query)
        => UseDb(db => ListSimple<ProjectPeopleDto>(db, "dbo.tbl_PM_ProjectPeople",
            "IDProject, IDStaff, IDContact, Id, Type, Code, Name, ShortName, Avatar, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, Role, Rate",
            query, "IDProject", "IDStaff"));

    public Task<ProjectPeopleDto?> SavePeople(JsonElement item, string user, int? id = null)
        => UseDb(db => SavePeople(db, item, user, id));

    public Task<bool> DeleteResource(string table, string ids, string user)
        => UseDb(db => SoftDelete(db, table, ids, user));

    public Task<bool> DisableResource(string table, string ids, bool disabled, string user)
        => UseDb(db => SetDisabled(db, table, ids, disabled, user));

    private static async Task<IReadOnlyList<T>> ListSimple<T>(
        IDataAccess db,
        string table,
        string columns,
        Dictionary<string, string> query,
        params string[] intFilters)
    {
        var where = new StringBuilder(" WHERE 1=1 ");
        var args = new Dictionary<string, object?>();
        if (!QueryMap.IncludeDeleted(query))
        {
            where.Append(" AND IsDeleted = 0 ");
        }

        var disabled = QueryMap.Flag(query, "IsDisabled");
        if (disabled is bool d)
        {
            where.Append(" AND IsDisabled = @IsDisabled ");
            args["IsDisabled"] = d;
        }
        else if (!query.TryGetValue("IsDisabled", out var skipped) || !string.Equals(skipped, "skipped", StringComparison.OrdinalIgnoreCase))
        {
            where.Append(" AND IsDisabled = 0 ");
        }

        if (query.TryGetValue("Keyword", out var keyword) && !string.IsNullOrWhiteSpace(keyword))
        {
            where.Append(" AND (Name LIKE @Keyword OR Code LIKE @Keyword) ");
            args["Keyword"] = "%" + keyword + "%";
        }

        foreach (var key in intFilters.Concat(["Id"]))
        {
            if (!query.TryGetValue(key, out var raw))
            {
                continue;
            }

            var ids = QueryMap.ParseIds(raw);
            if (ids.Count == 0)
            {
                continue;
            }

            where.Append($" AND {key} IN @{key} ");
            args[key] = ids;
        }

        args["Skip"] = QueryMap.Skip(query);
        args["Take"] = QueryMap.Take(query);
        var sql = $"""
            SELECT {columns}
            FROM {table}
            {where}
            ORDER BY CASE WHEN Sort IS NULL THEN 1 ELSE 0 END, Sort, Id
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY
            """;
        return await db.QueryAsync<T>(sql, args);
    }

    private async Task<SpaceDto?> GetSpace(IDataAccess db, int id)
    {
        var space = await db.QueryFirstOrDefaultAsync<SpaceDto>(
            """
            SELECT IDBrannch, IDWorkspace, Id, Code, Name, Icon, Color, Remark, Sort, IsPrivate, IsDisabled, IsDeleted,
                   CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, ViewConfig
            FROM dbo.tbl_PM_Space WHERE Id = @Id;
            """,
            new { Id = id });
        if (space is null)
        {
            return null;
        }

        var statuses = await db.QueryAsync<SpaceStatusDto>(
            """
            SELECT IDSpace, IDProject, Id, Code, Name, Type, Icon, Color, Remark, Sort, IsDisabled, IsDeleted,
                   CreatedBy, ModifiedBy, CreatedDate, ModifiedDate
            FROM dbo.tbl_PM_SpaceStatus
            WHERE IDSpace = @Id AND IsDeleted = 0
            ORDER BY Sort, Id;
            """,
            new { Id = id });
        space.SpaceStatus = statuses.ToList();
        return space;
    }

    private async Task<SpaceDto?> SaveSpace(IDataAccess db, JsonElement item, string user)
    {
        var id = JsonPatch.Int(item, "Id") ?? 0;
        var now = DateTime.Now;
        if (id > 0)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_Space
                SET IDBrannch = COALESCE(@IDBrannch, IDBrannch),
                    IDWorkspace = COALESCE(@IDWorkspace, IDWorkspace),
                    Code = COALESCE(@Code, Code),
                    Name = COALESCE(@Name, Name),
                    Icon = COALESCE(@Icon, Icon),
                    Color = COALESCE(@Color, Color),
                    Remark = COALESCE(@Remark, Remark),
                    Sort = COALESCE(@Sort, Sort),
                    IsPrivate = COALESCE(@IsPrivate, IsPrivate),
                    ViewConfig = COALESCE(@ViewConfig, ViewConfig),
                    ModifiedBy = @User,
                    ModifiedDate = @Now
                WHERE Id = @Id;
                """,
                SpaceArgs(item, user, now, id));
        }
        else
        {
            id = await db.ExecuteScalarAsync<int>(
                """
                INSERT INTO dbo.tbl_PM_Space
                (IDBrannch, IDWorkspace, Code, Name, Icon, Color, Remark, Sort, IsPrivate, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, ViewConfig)
                OUTPUT INSERTED.Id
                VALUES (@IDBrannch, @IDWorkspace, @Code, @Name, @Icon, @Color, @Remark, @Sort, ISNULL(@IsPrivate, 0), 0, 0, @User, @User, @Now, @Now, @ViewConfig);
                """,
                SpaceArgs(item, user, now, 0));
        }

        foreach (var deleted in JsonPatch.IntArray(item, "DeletedSpaceStatus"))
        {
            await db.ExecuteAsync(
                "UPDATE dbo.tbl_PM_SpaceStatus SET IsDeleted = 1, ModifiedBy = @User, ModifiedDate = @Now WHERE Id = @Id;",
                new { Id = deleted, User = user, Now = now });
        }

        foreach (var status in JsonPatch.Array(item, "SpaceStatus"))
        {
            await SaveSpaceStatus(db, status, user, JsonPatch.Int(status, "Id"), id);
        }

        return await GetSpace(db, id);
    }

    private static object SpaceArgs(JsonElement item, string user, DateTime now, int id) => new
    {
        Id = id,
        IDBrannch = JsonPatch.Int(item, "IDBrannch") ?? JsonPatch.Int(item, "IDBranch"),
        IDWorkspace = JsonPatch.Int(item, "IDWorkspace"),
        Code = JsonPatch.Str(item, "Code"),
        Name = JsonPatch.Str(item, "Name"),
        Icon = JsonPatch.Str(item, "Icon"),
        Color = JsonPatch.Str(item, "Color"),
        Remark = JsonPatch.Str(item, "Remark"),
        Sort = JsonPatch.Int(item, "Sort"),
        IsPrivate = JsonPatch.Bool(item, "IsPrivate"),
        ViewConfig = JsonPatch.Str(item, "ViewConfig"),
        User = user,
        Now = now
    };

    private async Task<WorkspaceDto?> SaveWorkspace(IDataAccess db, JsonElement item, string user)
    {
        var id = JsonPatch.Int(item, "Id") ?? 0;
        var now = DateTime.Now;
        if (id <= 0)
        {
            id = await db.ExecuteScalarAsync<int>(
                """
                INSERT INTO dbo.tbl_PM_Workspace
                (IDBranch, Code, Name, Icon, Color, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate)
                OUTPUT INSERTED.Id
                VALUES (@IDBranch, @Code, @Name, @Icon, @Color, @Remark, @Sort, 0, 0, @User, @User, @Now, @Now);
                """,
                new
                {
                    IDBranch = JsonPatch.Int(item, "IDBranch") ?? 1,
                    Code = JsonPatch.Str(item, "Code"),
                    Name = JsonPatch.Str(item, "Name"),
                    Icon = JsonPatch.Str(item, "Icon"),
                    Color = JsonPatch.Str(item, "Color"),
                    Remark = JsonPatch.Str(item, "Remark"),
                    Sort = JsonPatch.Int(item, "Sort"),
                    User = user,
                    Now = now
                });
        }
        else
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_Workspace
                SET Code = COALESCE(@Code, Code), Name = COALESCE(@Name, Name), Icon = COALESCE(@Icon, Icon),
                    Color = COALESCE(@Color, Color), Remark = COALESCE(@Remark, Remark), Sort = COALESCE(@Sort, Sort),
                    ModifiedBy = @User, ModifiedDate = @Now
                WHERE Id = @Id;
                """,
                new
                {
                    Id = id,
                    Code = JsonPatch.Str(item, "Code"),
                    Name = JsonPatch.Str(item, "Name"),
                    Icon = JsonPatch.Str(item, "Icon"),
                    Color = JsonPatch.Str(item, "Color"),
                    Remark = JsonPatch.Str(item, "Remark"),
                    Sort = JsonPatch.Int(item, "Sort"),
                    User = user,
                    Now = now
                });
        }

        return await GetWorkspace(id);
    }

    private async Task<SpaceStatusDto?> SaveSpaceStatus(IDataAccess db, JsonElement item, string user, int? id, int? spaceId = null)
    {
        var rowId = id ?? JsonPatch.Int(item, "Id") ?? 0;
        var now = DateTime.Now;
        if (rowId > 0)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_SpaceStatus
                SET IDSpace = COALESCE(@IDSpace, IDSpace), IDProject = COALESCE(@IDProject, IDProject),
                    Code = COALESCE(@Code, Code), Name = COALESCE(@Name, Name), Type = COALESCE(@Type, Type),
                    Icon = COALESCE(@Icon, Icon), Color = COALESCE(@Color, Color), Remark = COALESCE(@Remark, Remark),
                    Sort = COALESCE(@Sort, Sort), ModifiedBy = @User, ModifiedDate = @Now
                WHERE Id = @Id;
                """,
                StatusArgs(item, user, now, rowId, spaceId));
        }
        else
        {
            rowId = await db.ExecuteScalarAsync<int>(
                """
                INSERT INTO dbo.tbl_PM_SpaceStatus
                (IDSpace, IDProject, Code, Name, Type, Icon, Color, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate)
                OUTPUT INSERTED.Id
                VALUES (@IDSpace, @IDProject, @Code, @Name, ISNULL(@Type, N'Active'), @Icon, @Color, @Remark, @Sort, 0, 0, @User, @User, @Now, @Now);
                """,
                StatusArgs(item, user, now, 0, spaceId));
        }

        return await db.QueryFirstOrDefaultAsync<SpaceStatusDto>(
            "SELECT IDSpace, IDProject, Id, Code, Name, Type, Icon, Color, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate FROM dbo.tbl_PM_SpaceStatus WHERE Id = @Id;",
            new { Id = rowId });
    }

    private static object StatusArgs(JsonElement item, string user, DateTime now, int id, int? spaceId) => new
    {
        Id = id,
        IDSpace = JsonPatch.Int(item, "IDSpace") ?? spaceId,
        IDProject = JsonPatch.Int(item, "IDProject"),
        Code = JsonPatch.Str(item, "Code"),
        Name = JsonPatch.Str(item, "Name"),
        Type = JsonPatch.Str(item, "Type"),
        Icon = JsonPatch.Str(item, "Icon"),
        Color = JsonPatch.Str(item, "Color"),
        Remark = JsonPatch.Str(item, "Remark"),
        Sort = JsonPatch.Int(item, "Sort"),
        User = user,
        Now = now
    };

    private async Task<ViewDto?> SaveView(IDataAccess db, JsonElement item, string user, int? id)
    {
        var rowId = id ?? JsonPatch.Int(item, "Id") ?? 0;
        var now = DateTime.Now;
        if (rowId > 0)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_View
                SET IDProject = COALESCE(@IDProject, IDProject), Code = COALESCE(@Code, Code), Name = COALESCE(@Name, Name),
                    Type = COALESCE(@Type, Type), Icon = COALESCE(@Icon, Icon), Color = COALESCE(@Color, Color),
                    Remark = COALESCE(@Remark, Remark), Sort = COALESCE(@Sort, Sort), ViewConfig = COALESCE(@ViewConfig, ViewConfig),
                    IsPrivate = COALESCE(@IsPrivate, IsPrivate), ModifiedBy = @User, ModifiedDate = @Now
                WHERE Id = @Id;
                """,
                ViewArgs(item, user, now, rowId));
        }
        else
        {
            rowId = await db.ExecuteScalarAsync<int>(
                """
                INSERT INTO dbo.tbl_PM_View
                (IDProject, Code, Name, Type, Icon, Color, Remark, Sort, IsPrivate, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, ViewConfig)
                OUTPUT INSERTED.Id
                VALUES (@IDProject, @Code, @Name, @Type, @Icon, @Color, @Remark, @Sort, ISNULL(@IsPrivate, 0), 0, 0, @User, @User, @Now, @Now, @ViewConfig);
                """,
                ViewArgs(item, user, now, 0));
        }

        return await GetView(rowId);
    }

    private static object ViewArgs(JsonElement item, string user, DateTime now, int id) => new
    {
        Id = id,
        IDProject = JsonPatch.Int(item, "IDProject"),
        Code = JsonPatch.Str(item, "Code"),
        Name = JsonPatch.Str(item, "Name"),
        Type = JsonPatch.Str(item, "Type"),
        Icon = JsonPatch.Str(item, "Icon"),
        Color = JsonPatch.Str(item, "Color"),
        Remark = JsonPatch.Str(item, "Remark"),
        Sort = JsonPatch.Int(item, "Sort"),
        IsPrivate = JsonPatch.Bool(item, "IsPrivate"),
        ViewConfig = JsonPatch.Str(item, "ViewConfig"),
        User = user,
        Now = now
    };

    private async Task<IReadOnlyList<TaskLinkDto>> ListLinks(IDataAccess db, Dictionary<string, string> query)
    {
        var where = new StringBuilder(" WHERE 1=1 ");
        var args = new Dictionary<string, object?>();
        if (!QueryMap.IncludeDeleted(query))
        {
            where.Append(" AND IsDeleted = 0 ");
        }

        where.Append(" AND IsDisabled = 0 ");
        if (query.TryGetValue("Source", out var source))
        {
            var ids = QueryMap.ParseIds(source);
            if (ids.Count > 0)
            {
                where.Append(" AND Source IN @Source ");
                args["Source"] = ids;
            }
        }

        if (query.TryGetValue("Target", out var target))
        {
            var ids = QueryMap.ParseIds(target);
            if (ids.Count > 0)
            {
                where.Append(" AND Target IN @Target ");
                args["Target"] = ids;
            }
        }

        args["Skip"] = QueryMap.Skip(query);
        args["Take"] = Math.Max(QueryMap.Take(query), 2000);
        return await db.QueryAsync<TaskLinkDto>(
            $"""
            SELECT Id, Type, Source, Target, Code, Name, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate
            FROM dbo.tbl_PM_TaskLink
            {where}
            ORDER BY Id
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY
            """,
            args);
    }

    private async Task<TaskLinkDto?> SaveLink(IDataAccess db, JsonElement item, string user, int? id)
    {
        var rowId = id ?? JsonPatch.Int(item, "Id") ?? 0;
        var now = DateTime.Now;
        if (rowId > 0)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_TaskLink
                SET Type = COALESCE(@Type, Type), Source = COALESCE(@Source, Source), Target = COALESCE(@Target, Target),
                    Code = COALESCE(@Code, Code), Name = COALESCE(@Name, Name), Remark = COALESCE(@Remark, Remark),
                    Sort = COALESCE(@Sort, Sort), ModifiedBy = @User, ModifiedDate = @Now
                WHERE Id = @Id;
                """,
                new
                {
                    Id = rowId,
                    Type = JsonPatch.Str(item, "Type"),
                    Source = JsonPatch.Int(item, "Source"),
                    Target = JsonPatch.Int(item, "Target"),
                    Code = JsonPatch.Str(item, "Code"),
                    Name = JsonPatch.Str(item, "Name"),
                    Remark = JsonPatch.Str(item, "Remark"),
                    Sort = JsonPatch.Int(item, "Sort"),
                    User = user,
                    Now = now
                });
        }
        else
        {
            rowId = await db.ExecuteScalarAsync<int>(
                """
                INSERT INTO dbo.tbl_PM_TaskLink
                (Type, Source, Target, Code, Name, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate)
                OUTPUT INSERTED.Id
                VALUES (ISNULL(@Type, N'0'), @Source, @Target, @Code, @Name, @Remark, @Sort, 0, 0, @User, @User, @Now, @Now);
                """,
                new
                {
                    Type = JsonPatch.Str(item, "Type"),
                    Source = JsonPatch.Int(item, "Source") ?? 0,
                    Target = JsonPatch.Int(item, "Target") ?? 0,
                    Code = JsonPatch.Str(item, "Code"),
                    Name = JsonPatch.Str(item, "Name"),
                    Remark = JsonPatch.Str(item, "Remark"),
                    Sort = JsonPatch.Int(item, "Sort"),
                    User = user,
                    Now = now
                });
        }

        return await GetLink(rowId);
    }

    private async Task<TaskAssignmentDto?> SaveAssignment(IDataAccess db, JsonElement item, string user, int? id)
    {
        var rowId = id ?? JsonPatch.Int(item, "Id") ?? 0;
        var now = DateTime.Now;
        if (rowId > 0)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_TaskAssignment
                SET IDTask = COALESCE(@IDTask, IDTask), IDPerson = COALESCE(@IDPerson, IDPerson), Type = COALESCE(@Type, Type),
                    Code = COALESCE(@Code, Code), Name = COALESCE(@Name, Name), Remark = COALESCE(@Remark, Remark),
                    Sort = COALESCE(@Sort, Sort), ModifiedBy = @User, ModifiedDate = @Now
                WHERE Id = @Id;
                """,
                AssignmentArgs(item, user, now, rowId));
        }
        else
        {
            rowId = await db.ExecuteScalarAsync<int>(
                """
                INSERT INTO dbo.tbl_PM_TaskAssignment
                (IDTask, IDPerson, Type, Code, Name, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate)
                OUTPUT INSERTED.Id
                VALUES (@IDTask, @IDPerson, ISNULL(@Type, N'Assignee'), @Code, @Name, @Remark, @Sort, 0, 0, @User, @User, @Now, @Now);
                """,
                AssignmentArgs(item, user, now, 0));
        }

        return await db.QueryFirstOrDefaultAsync<TaskAssignmentDto>(
            "SELECT IDTask, IDPerson, Id, Type, Code, Name, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate FROM dbo.tbl_PM_TaskAssignment WHERE Id = @Id;",
            new { Id = rowId });
    }

    private static object AssignmentArgs(JsonElement item, string user, DateTime now, int id) => new
    {
        Id = id,
        IDTask = JsonPatch.Int(item, "IDTask") ?? 0,
        IDPerson = JsonPatch.Int(item, "IDPerson") ?? 0,
        Type = JsonPatch.Str(item, "Type"),
        Code = JsonPatch.Str(item, "Code"),
        Name = JsonPatch.Str(item, "Name"),
        Remark = JsonPatch.Str(item, "Remark"),
        Sort = JsonPatch.Int(item, "Sort"),
        User = user,
        Now = now
    };

    private async Task<ProjectPeopleDto?> SavePeople(IDataAccess db, JsonElement item, string user, int? id)
    {
        var rowId = id ?? JsonPatch.Int(item, "Id") ?? 0;
        var now = DateTime.Now;
        if (rowId > 0)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_ProjectPeople
                SET IDProject = COALESCE(@IDProject, IDProject), IDStaff = COALESCE(@IDStaff, IDStaff), IDContact = COALESCE(@IDContact, IDContact),
                    Type = COALESCE(@Type, Type), Code = COALESCE(@Code, Code), Name = COALESCE(@Name, Name),
                    ShortName = COALESCE(@ShortName, ShortName), Avatar = COALESCE(@Avatar, Avatar), Remark = COALESCE(@Remark, Remark),
                    Sort = COALESCE(@Sort, Sort), Role = COALESCE(@Role, Role), Rate = COALESCE(@Rate, Rate),
                    ModifiedBy = @User, ModifiedDate = @Now
                WHERE Id = @Id;
                """,
                PeopleArgs(item, user, now, rowId));
        }
        else
        {
            rowId = await db.ExecuteScalarAsync<int>(
                """
                INSERT INTO dbo.tbl_PM_ProjectPeople
                (IDProject, IDStaff, IDContact, Type, Code, Name, ShortName, Avatar, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, Role, Rate)
                OUTPUT INSERTED.Id
                VALUES (@IDProject, @IDStaff, @IDContact, ISNULL(@Type, N'Member'), @Code, @Name, @ShortName, @Avatar, @Remark, @Sort, 0, 0, @User, @User, @Now, @Now, @Role, @Rate);
                """,
                PeopleArgs(item, user, now, 0));
        }

        return await db.QueryFirstOrDefaultAsync<ProjectPeopleDto>(
            "SELECT IDProject, IDStaff, IDContact, Id, Type, Code, Name, ShortName, Avatar, Remark, Sort, IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, Role, Rate FROM dbo.tbl_PM_ProjectPeople WHERE Id = @Id;",
            new { Id = rowId });
    }

    private static object PeopleArgs(JsonElement item, string user, DateTime now, int id) => new
    {
        Id = id,
        IDProject = JsonPatch.Int(item, "IDProject") ?? 0,
        IDStaff = JsonPatch.Int(item, "IDStaff"),
        IDContact = JsonPatch.Int(item, "IDContact"),
        Type = JsonPatch.Str(item, "Type"),
        Code = JsonPatch.Str(item, "Code"),
        Name = JsonPatch.Str(item, "Name"),
        ShortName = JsonPatch.Str(item, "ShortName"),
        Avatar = JsonPatch.Str(item, "Avatar"),
        Remark = JsonPatch.Str(item, "Remark"),
        Sort = JsonPatch.Int(item, "Sort"),
        Role = JsonPatch.Str(item, "Role"),
        Rate = JsonPatch.Dec(item, "Rate"),
        User = user,
        Now = now
    };
}
