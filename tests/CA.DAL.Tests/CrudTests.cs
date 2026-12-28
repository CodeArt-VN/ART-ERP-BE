using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using System.Text.Json;
using Xunit;

namespace CA.DAL.Tests;

[Table("dbo.tbl_Test_Item")]
public sealed class ItemDto
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    [Column("IDBranch")] public int BranchId { get; set; }
    [Required, MaxLength(10)] public string Code { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Status { get; set; }
    public int? Sort { get; set; }
    public decimal Price { get; set; }
    public DateTime? DueDate { get; set; }
    public bool IsOpen { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsDisabled { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
    public string? ModifiedBy { get; set; }
    public DateTime ModifiedDate { get; set; }
    [QueryField(Hidden = true)] public string? Secret { get; set; }
    [ComputedField("t.[Price] * 2")] public decimal DoublePrice { get; set; }
    [NotMapped] public List<string> Extra { get; set; } = [];
}

public sealed class CrudTests
{
    private readonly FakeDataAccess _db = new() { Row = new ItemDto { Id = 1 } };

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private async Task<string> List(QueryRequest query, CrudScope? scope = null, bool allowDeleted = false)
    {
        await _db.ListAsync<ItemDto>(query, scope, allowDeleted);
        return _db.Sql;
    }

    private Task<string> Filter(params FilterNode[] nodes)
        => List(new QueryRequest { Transform = new QueryTransform { Filter = FilterNode.Group("AND", nodes) } });

    [Fact]
    public async Task List_context_keeps_scope_and_selects_without_paging()
    {
        var list = new CrudListContext<ItemDto>
        {
            Context = new CrudContext
            {
                Db = _db,
                Http = new Microsoft.AspNetCore.Http.DefaultHttpContext(),
                User = "tester",
                Query = new Dictionary<string, string>()
            },
            Query = new QueryRequest(),
            Scope = new CrudScope().Equal(nameof(ItemDto.BranchId), 3)
        };

        await list.SelectAsync<int>(list.Query, nameof(ItemDto.Id));
        Assert.StartsWith("SELECT t.[Id] AS [Id] FROM", _db.Sql);
        Assert.Contains("t.[IDBranch] = @", _db.Sql);
        Assert.DoesNotContain("OFFSET", _db.Sql);

        await list.ListAsync(new QueryRequest(), new CrudScope().In(nameof(ItemDto.Id), [1, 2]));
        Assert.Contains("t.[IDBranch] = @", _db.Sql);
        Assert.Contains("t.[Id] IN (", _db.Sql);
        await list.ListAsync();
        Assert.DoesNotContain("t.[Id] IN (", _db.Sql);

        Assert.Throws<InvalidOperationException>(() => { _ = list.SelectAsync<string>(list.Query, nameof(ItemDto.Secret)); });
    }

    [Fact]
    public void Save_context_exposes_original_row_and_raw_body()
    {
        var context = new CrudContext
        {
            Db = _db,
            Http = new Microsoft.AspNetCore.Http.DefaultHttpContext(),
            User = "tester",
            Query = new Dictionary<string, string>()
        };
        var update = new CrudSaveContext<ItemDto>
        {
            Context = context,
            Changes = CrudChanges<ItemDto>.ForPatch(new ItemDto { Id = 5, Status = "Code" }, Json("""{"Status":"Done","Children":[1,2]}"""))
        };

        Assert.Equal("Code", update.Original!.Status);
        Assert.Equal(5, update.Original.Id);
        Assert.Equal("Done", update.Item.Status);
        Assert.Equal(new CrudFieldChange("Status", "Code", "Done"), Assert.Single(update.Diff()));
        var unchanged = CrudChanges<ItemDto>.ForPatch(new ItemDto { Status = "Code" }, Json("""{"Status":"Code"}"""));
        Assert.Empty(unchanged.Diff());
        Assert.Equal([1, 2], update.ReadBody<List<int>>("children")!);
        Assert.Null(update.ReadBody<List<int>>("Missing"));
        Assert.Throws<CrudException>(() => update.ReadBody<int>("Children"));

        var create = new CrudSaveContext<ItemDto> { Context = context, Changes = CrudChanges<ItemDto>.ForInsert(Json("""{"Code":"A"}""")) };
        Assert.Null(create.Original);
        Assert.Empty(create.Diff());
        Assert.Equal("A", create.ReadBody<string>("Code"));
    }

    [Fact]
    public async Task List_selects_mapped_fields_with_defaults()
    {
        var sql = await List(new QueryRequest());
        Assert.Contains("t.[IDBranch] AS [BranchId]", sql);
        Assert.Contains("(t.[Price] * 2) AS [DoublePrice]", sql);
        Assert.DoesNotContain("[Secret]", sql);
        Assert.DoesNotContain("Extra", sql);
        Assert.Contains("FROM [dbo].[tbl_Test_Item] AS t WHERE t.[TenantId] = @", sql);
        Assert.Contains("t.[IsDeleted] = 0", sql);
        Assert.Contains("t.[IsDisabled] = 0", sql);
        Assert.Contains("ORDER BY CASE WHEN t.[Sort] IS NULL THEN 1 ELSE 0 END, t.[Sort], t.[Id]", sql);
        Assert.Contains(7, _db.Values);
    }

    [Theory]
    [InlineData("Missing")]
    [InlineData("Secret")]
    [InlineData("TenantId")]
    [InlineData("IsDeleted")]
    [InlineData("Extra")]
    [InlineData("IDBranch")]
    [InlineData("Code]; DROP TABLE x;--")]
    public async Task Unknown_or_hidden_fields_are_rejected(string field)
        => await Assert.ThrowsAsync<CrudException>(() => Filter(FilterNode.Where(field, "=", "1")));

    [Fact]
    public async Task Field_names_are_case_insensitive()
        => Assert.Contains("t.[IDBranch] = @", await Filter(FilterNode.Where("branchid", "=", 3)));

    [Fact]
    public async Task Operators_are_checked_per_type()
    {
        await Assert.ThrowsAsync<CrudException>(() => Filter(FilterNode.Where("Price", "contains", "1")));
        await Assert.ThrowsAsync<CrudException>(() => Filter(FilterNode.Where("Code", "= 1 OR 1=1 --", "1")));
        await Assert.ThrowsAsync<CrudException>(() => Filter(FilterNode.Where("Price", ">", "abc")));
    }

    [Fact]
    public async Task Legacy_operators_are_translated()
    {
        var sql = await Filter(
            FilterNode.Where("Name", "like", "%a_b%"),
            FilterNode.Where("IsOpen", "1", "x"),
            FilterNode.Where("DueDate", "=", "NULL"),
            FilterNode.Where("Status", "IN", "[\"Open\",\"Done\"]"));
        Assert.Contains("t.[Name] LIKE @", sql);
        Assert.Contains("%a\\_b%", _db.Values);
        Assert.Contains(true, _db.Values);
        Assert.Contains("t.[DueDate] IS NULL", sql);
        Assert.Contains("t.[Status] IN (@", sql);
    }

    [Fact]
    public async Task Groups_ranges_and_null_lists()
    {
        var sql = await Filter(
            FilterNode.Group("OR", FilterNode.Where("Price", "between", new[] { 1, 5 }), FilterNode.Where("Code", "starts with", "A")),
            FilterNode.Where("Sort", "IN", new object?[] { 1, null }));
        Assert.Contains("(t.[Price] BETWEEN @", sql);
        Assert.Contains(" OR t.[Code] LIKE @", sql);
        Assert.Contains("OR t.[Sort] IS NULL)", sql);
    }

    [Fact]
    public async Task Large_in_lists_use_openjson()
        => Assert.Contains("OPENJSON(@", await Filter(FilterNode.Where("Id", "IN", Enumerable.Range(1, 100).ToArray())));

    [Fact]
    public async Task Filter_limits_are_enforced()
    {
        var node = FilterNode.Where("Id", "=", 1);
        for (var i = 0; i < 10; i++) node = FilterNode.Group("AND", node);
        await Assert.ThrowsAsync<CrudException>(() => Filter(node));
        await Assert.ThrowsAsync<CrudException>(() => Filter(Enumerable.Range(0, 101).Select(i => FilterNode.Where("Id", "=", i)).ToArray()));
    }

    [Fact]
    public async Task Scope_sorting_paging_and_time_frame()
    {
        var sql = await List(new QueryRequest
        {
            Keyword = "x",
            TimeFrame = new TimeFrame
            {
                Dimension = "DueDate",
                From = new TimeConfig { Type = "Relative", Period = "Day", Amount = 1, IsPastDate = true },
                To = new TimeConfig { Type = "Absolute", Value = new DateTime(2030, 1, 1) }
            },
            OrderBy = [new QueryColumn { Property = "Price", Method = "desc" }],
            Take = 1_000_000
        }, new CrudScope().In("BranchId", [1, 2]));
        Assert.Contains("t.[IDBranch] IN (@", sql);
        Assert.Contains("(t.[Code] LIKE @", sql);
        Assert.Contains("t.[DueDate] >= @", sql);
        Assert.Contains("ORDER BY t.[Price] DESC, t.[Id]", sql);
        Assert.Contains(DateTime.Today.AddDays(-1), _db.Values);
        Assert.Contains(_db.Options.MaxTake, _db.Values);
    }

    [Fact]
    public async Task Disabled_and_deleted_defaults()
    {
        Assert.DoesNotContain("t.[IsDisabled] = 0", await Filter(FilterNode.Where("IsDisabled", "=", true)));
        await Assert.ThrowsAsync<CrudException>(() => List(new QueryRequest { IncludeDeleted = true }));
        Assert.DoesNotContain("t.[IsDeleted] = 0", await List(new QueryRequest { IncludeDeleted = true }, allowDeleted: true));
    }

    [Fact]
    public async Task Legacy_query_string_is_converted()
    {
        var advanced = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            """{"Schema":{"Code":"X"},"CompareBy":[{"Property":"Nope"}],"TimeFrame":{"From":{"Type":"Relative","IsPastDate":null,"Amount":null,"Value":""}},"Transform":{"Filter":{"Dimension":"logical","Operator":"AND","Logicals":[{"Dimension":"Code","Operator":"<>","Value":"Z"}]}}}"""));
        var query = LegacyQuery.Parse<ItemDto>(new Dictionary<string, string>
        {
            ["BranchId"] = "1,2,3",
            ["Name"] = "abc",
            ["Status"] = "Open",
            ["Price_ge"] = "10",
            ["DueDateFrom"] = "2026-01-01",
            ["DueDateTo"] = "null",
            ["IsDisabled"] = "skipped",
            ["SelectedBranch"] = "5",
            ["SortBy"] = "[Price_desc,Unknown]",
            ["Skip"] = "20",
            ["Take"] = "10",
            ["_AdvanceConfig"] = advanced
        });
        var sql = await List(query);
        Assert.Contains("t.[IDBranch] IN (@", sql);
        Assert.Contains("t.[Name] LIKE @", sql);
        Assert.Contains("t.[Status] IN (@", sql);
        Assert.Contains("t.[Price] >= @", sql);
        Assert.Contains("t.[DueDate] >= @", sql);
        Assert.DoesNotContain("t.[DueDate] <= @", sql);
        Assert.Contains("t.[Code] <> @", sql);
        Assert.DoesNotContain("IsDisabled] = 0", sql);
        Assert.Contains("ORDER BY t.[Price] DESC, t.[Id]", sql);
        Assert.Equal(20, query.Skip);
    }

    [Fact]
    public async Task Aggregate_uses_internal_aliases()
    {
        _db.Row = new Dictionary<string, object?> { ["c0"] = "2026-12", ["c1"] = 5m };
        var rows = await _db.AggregateAsync<ItemDto>(new QueryRequest
        {
            Interval = new QueryColumn { Property = "DueDate", Type = "Month", Title = "Tháng" },
            MeasureBy = [new QueryColumn { Property = "Price", Method = "average", Title = "Avg] --" }]
        });
        Assert.Contains("AS [c0]", _db.Sql);
        Assert.Contains("GROUP BY CONVERT(char(7), t.[DueDate], 23)", _db.Sql);
        Assert.DoesNotContain("Avg]", _db.Sql);
        Assert.Equal(DbRole.ReadOnly, _db.Calls[^1].Role);
        Assert.Equal(5m, rows[0]["Avg] --"]);
    }

    [Fact]
    public async Task Insert_writes_sent_fields_and_audit()
    {
        await _db.InsertAsync<ItemDto>(Json("""{"Code":"  A1 ","branchId":"4","CreatedBy":"hacker","IsDeleted":true,"Unknown":1,"DoublePrice":9}"""), "me");
        var (sql, values, _) = _db.Calls[0];
        Assert.StartsWith("INSERT INTO [dbo].[tbl_Test_Item] ([IDBranch], [Code], [CreatedBy], [CreatedDate], [ModifiedBy], [ModifiedDate], [IsDeleted], [IsDisabled], [TenantId])", sql);
        Assert.Contains("A1", values.Values);
        Assert.Contains(4, values.Values);
        Assert.Contains("me", values.Values);
        Assert.DoesNotContain("hacker", values.Values);
    }

    [Fact]
    public async Task Patch_updates_only_sent_fields()
    {
        Assert.True(await _db.PatchAsync<ItemDto>(1, Json("""{"Id":1,"Name":null,"Price":2.5}"""), "me"));
        Assert.StartsWith("UPDATE t SET t.[Name] = @__p0, t.[Price] = @__p1, t.[ModifiedBy] = @__p2, t.[ModifiedDate] = @__p3 FROM", _db.Sql);
        await Assert.ThrowsAsync<CrudException>(() => _db.PatchAsync<ItemDto>(1, Json("""{"Price":null}"""), "me"));
    }

    [Fact]
    public void Data_annotations_are_validated()
    {
        Assert.Throws<CrudException>(() => CrudChanges<ItemDto>.ForInsert(Json("{}")).Validate());
        CrudChanges<ItemDto>.ForInsert(Json("""{"Code":"A"}""")).Validate();
        CrudChanges<ItemDto>.ForPatch(new ItemDto(), Json("""{"Name":"x"}""")).Validate();
        Assert.Throws<CrudException>(() => CrudChanges<ItemDto>.ForPatch(new ItemDto(), Json("""{"Code":"01234567890"}""")).Validate());
    }

    [Fact]
    public async Task Delete_and_disable_use_one_json_parameter()
    {
        await _db.DeleteAsync<ItemDto>([1, 2, 2], "me");
        Assert.StartsWith("UPDATE t SET t.[IsDeleted] = 1", _db.Sql);
        Assert.Contains("OPENJSON(@", _db.Sql);
        Assert.Contains("[1,2]", _db.Values);
        await _db.SetDisabledAsync<ItemDto>([1], true, "me");
        Assert.StartsWith("UPDATE t SET t.[IsDisabled] = @", _db.Sql);
        await Assert.ThrowsAsync<CrudException>(() => _db.DeleteAsync<ItemDto>([], "me"));
    }
}
