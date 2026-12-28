using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

const string Usage = """
    Usage:
      CA.DtoGen --module PM [--service CA.PM] [--schema dbo] [--only A,B] [--exclude C,D] [--out <Features dir>] [--dry-run]
      CA.DtoGen --table dbo.tbl_PM_Task [--service CA.PM] [--name Task] [--dry-run]
      CA.DtoGen --table dbo.tbl_PM_Task --namespace CA.PM.Features.Task --out Features/Task/BS [--name Task]
    Connection: CA_DTOGEN_CONNECTION, or ConnectionStrings:Default in the service appsettings.json.
    """;

var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
var dryRun = false;
for (var i = 0; i < args.Length; i++)
{
    var key = args[i].TrimStart('-');
    if (key.Equals("dry-run", StringComparison.OrdinalIgnoreCase))
    {
        dryRun = true;
        continue;
    }

    if (!args[i].StartsWith("--") || i + 1 >= args.Length) return Fail(Usage);
    options[key] = args[++i];
}

string? Option(string key) => options.TryGetValue(key, out var value) ? value : null;

var module = Option("module");
var table = Option("table");
if ((module is null) == (table is null)) return Fail(Usage);

var schema = Option("schema") ?? "dbo";
string? tableName = null;
if (table is not null)
{
    var parts = table.Split('.');
    if (parts.Length == 2) schema = parts[0];
    tableName = parts[^1];
}

var dtoOnly = tableName is not null && (Option("namespace") is not null || Option("out") is not null);
if (dtoOnly && (Option("namespace") is null || Option("out") is null)) return Fail(Usage);

if (!dtoOnly && module is null)
{
    var match = Regex.Match(tableName!, "^tbl_([A-Za-z0-9]+)_(.+)$", RegexOptions.IgnoreCase);
    if (!match.Success) return Fail($"Cannot infer the module from '{tableName}'. Pass --namespace and --out.");
    module = match.Groups[1].Value;
}

foreach (var identifier in new[] { schema, tableName, module, Option("name") })
{
    if (identifier is not null && !IsIdentifier(identifier)) return Fail($"Invalid identifier '{identifier}'.");
}

var service = Option("service") ?? (module is null ? null : $"CA.{module}");
if (service is not null && !Regex.IsMatch(service, @"^[A-Za-z_][A-Za-z0-9_.]*$")) return Fail($"Invalid service '{service}'.");
var serviceDir = service is null ? null : Path.Combine(FindBeRoot(), "src", "Services", service);
if (!dtoOnly && !Directory.Exists(serviceDir)) return Fail($"Service folder '{serviceDir}' was not found.");

var connectionString = Environment.GetEnvironmentVariable("CA_DTOGEN_CONNECTION");
if (string.IsNullOrWhiteSpace(connectionString) && serviceDir is not null) connectionString = ReadConnection(serviceDir);
if (string.IsNullOrWhiteSpace(connectionString))
{
    return Fail("Set CA_DTOGEN_CONNECTION or ConnectionStrings:Default in the service appsettings.json.");
}

await using var connection = new SqlConnection(connectionString);
await connection.OpenAsync();

if (dtoOnly)
{
    var name = Option("name") ?? tableName!.Split('_')[^1];
    var columns = await ReadColumns(connection, schema, tableName!);
    if (columns.Count == 0) return Fail($"Table '{schema}.{tableName}' was not found.");
    await Write(Path.Combine(Option("out")!, $"DTO_{name}.generated.cs"), Dto(schema, tableName!, name, Option("namespace")!, columns));
    return 0;
}

var prefix = $"tbl_{module}_";
var tables = tableName is not null ? [tableName] : await ReadTables(connection, schema, prefix);
if (tables.Count == 0) return Fail($"No tables named {schema}.{prefix}* were found.");

var only = NameSet(Option("only"));
var exclude = NameSet(Option("exclude"));
var features = Option("out") ?? Path.Combine(serviceDir!, "Features");
var generated = 0;
var skipped = new List<string>();

foreach (var current in tables)
{
    var domain = (tableName is not null ? Option("name") : null) ?? current[prefix.Length..];
    if (only.Count > 0 && !only.Contains(domain) && !only.Contains(current)) continue;
    if (exclude.Contains(domain) || exclude.Contains(current))
    {
        skipped.Add($"{current}: excluded");
        continue;
    }

    if (!IsIdentifier(domain))
    {
        skipped.Add($"{current}: invalid domain name");
        continue;
    }

    var columns = await ReadColumns(connection, schema, current);
    if (columns.Count == 0)
    {
        skipped.Add($"{current}: not found");
        continue;
    }

    var id = columns.FirstOrDefault(c => c.Name.Equals("Id", StringComparison.OrdinalIgnoreCase));
    if (id is null || id.Type != "int" || id.Nullable)
    {
        skipped.Add($"{current}: needs a non-null int Id column");
        continue;
    }

    if (!id.Identity) Console.Error.WriteLine($"Warning: {current}.Id is not an identity column, so inserts will fail.");

    var ns = $"{service}.Features.{domain}";
    var folder = Path.Combine(features, domain, "BS");
    await Write(Path.Combine(folder, $"DTO_{domain}.generated.cs"), Dto(schema, current, domain, ns, columns));

    var bs = Path.Combine(folder, $"BS_{domain}.cs");
    if (!File.Exists(bs)) await Write(bs, Bs(domain, ns));
    generated++;
}

Console.WriteLine($"{(dryRun ? "Dry run: " : string.Empty)}{generated} domain(s) for module {module}.");
foreach (var item in skipped) Console.WriteLine($"Skipped {item}");
return generated == 0 ? 1 : 0;

async Task Write(string path, string content)
{
    var exists = File.Exists(path);
    if (exists && (await File.ReadAllTextAsync(path)).ReplaceLineEndings() == content.ReplaceLineEndings())
    {
        Console.WriteLine($"Unchanged {path}");
        return;
    }

    var verb = exists ? "Updated" : "Created";
    if (!dryRun)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(path, content);
    }

    Console.WriteLine($"{(dryRun ? "Would be " + verb.ToLowerInvariant() : verb)} {path}");
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

static bool IsIdentifier(string value) => Regex.IsMatch(value, "^[A-Za-z_][A-Za-z0-9_]*$");

static HashSet<string> NameSet(string? value)
    => new((value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);

static string FindBeRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "ART.ERP.sln"))) return dir.FullName;
    }

    throw new InvalidOperationException("ART.ERP.sln was not found above the tool folder.");
}

static string? ReadConnection(string serviceDir)
{
    var path = Path.Combine(serviceDir, "appsettings.json");
    if (!File.Exists(path)) return null;
    using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
    return doc.RootElement.TryGetProperty("ConnectionStrings", out var strings) && strings.TryGetProperty("Default", out var value)
        ? value.GetString()
        : null;
}

static async Task<List<string>> ReadTables(SqlConnection connection, string schema, string prefix)
{
    await using var command = connection.CreateCommand();
    command.CommandText = """
        SELECT t.name FROM sys.tables t
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE s.name = @schema AND LEFT(t.name, LEN(@prefix)) = @prefix AND LEN(t.name) > LEN(@prefix)
        ORDER BY t.name
        """;
    command.Parameters.AddWithValue("@schema", schema);
    command.Parameters.AddWithValue("@prefix", prefix);
    var tables = new List<string>();
    await using var reader = await command.ExecuteReaderAsync();
    while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
    return tables;
}

static async Task<List<Column>> ReadColumns(SqlConnection connection, string schema, string tableName)
{
    var columns = new List<Column>();
    await using var command = connection.CreateCommand();
    command.CommandText = """
        SELECT c.name, TYPE_NAME(c.system_type_id), c.max_length, c.is_nullable, c.is_computed,
               CASE WHEN c.default_object_id <> 0 THEN 1 ELSE 0 END,
               CAST(ep.value AS nvarchar(4000)), c.is_identity
        FROM sys.columns c
        JOIN sys.objects o ON o.object_id = c.object_id
        JOIN sys.schemas s ON s.schema_id = o.schema_id
        LEFT JOIN sys.extended_properties ep
               ON ep.class = 1 AND ep.major_id = c.object_id AND ep.minor_id = c.column_id AND ep.name = N'MS_Description'
        WHERE s.name = @schema AND o.name = @table AND o.type IN ('U', 'V')
        ORDER BY c.column_id
        """;
    command.Parameters.AddWithValue("@schema", schema);
    command.Parameters.AddWithValue("@table", tableName);
    await using var reader = await command.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        columns.Add(new Column(reader.GetString(0), reader.GetString(1), reader.GetInt16(2), reader.GetBoolean(3), reader.GetBoolean(4), reader.GetInt32(5) == 1,
            reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetBoolean(7)));
    }

    return columns;
}

static string Dto(string schema, string tableName, string name, string ns, List<Column> columns)
{
    var system = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate", "IsDeleted", "IsDisabled", "TenantId"
    };

    var code = new StringBuilder();
    code.AppendLine("// <auto-generated>Generated by CA.DtoGen. Put extra fields in a separate partial class.</auto-generated>");
    code.AppendLine("#nullable enable");
    code.AppendLine("using System.ComponentModel.DataAnnotations;");
    code.AppendLine("using System.ComponentModel.DataAnnotations.Schema;");
    code.AppendLine("using CA.DAL;");
    code.AppendLine();
    code.AppendLine($"namespace {ns};");
    code.AppendLine();
    code.AppendLine($"/// <summary>Row of <c>{schema}.{tableName}</c>.</summary>");
    code.AppendLine($"[Table(\"{schema}.{tableName}\")]");
    code.AppendLine($"public partial class {name}Dto");
    code.AppendLine("{");

    var first = true;
    foreach (var column in columns)
    {
        var (type, isReference) = Map(column.Type);
        if (type is null)
        {
            Console.Error.WriteLine($"Skipped column '{tableName}.{column.Name}' of unsupported type '{column.Type}'.");
            continue;
        }

        if (!IsIdentifier(column.Name))
        {
            Console.Error.WriteLine($"Skipped column '{tableName}.{column.Name}' with an invalid name.");
            continue;
        }

        if (!first) code.AppendLine();
        first = false;

        var attributes = new List<string>();
        if (column.Type == "date") attributes.Add("Column(TypeName = \"date\")");
        if (column.Computed || column.Type == "timestamp") attributes.Add("QueryField(ReadOnly = true)");
        if (type == "string")
        {
            if (!column.Nullable && !column.HasDefault && !column.Computed && !system.Contains(column.Name)) attributes.Add("Required");
            var length = column.Type switch
            {
                "nvarchar" or "nchar" when column.MaxLength > 0 => column.MaxLength / 2,
                "varchar" or "char" when column.MaxLength > 0 => column.MaxLength,
                _ => 0
            };
            if (length > 0) attributes.Add($"MaxLength({length})");
        }

        var description = Regex.Replace(column.Description ?? string.Empty, @"\s+", " ").Trim();
        var summary = description.Length > 0 ? System.Security.SecurityElement.Escape(description) : $"{column.Name}.";
        code.AppendLine($"    /// <summary>{summary}</summary>");
        if (attributes.Count > 0) code.AppendLine($"    [{string.Join(", ", attributes)}]");
        var nullable = column.Nullable || (isReference && type != "string") || (type == "string" && (column.Nullable || system.Contains(column.Name)));
        var initializer = !nullable && type == "string" ? " = string.Empty;" : string.Empty;
        var property = Keywords.Contains(column.Name) ? "@" + column.Name : column.Name;
        code.AppendLine($"    public {type}{(nullable ? "?" : string.Empty)} {property} {{ get; set; }}{initializer}");
    }

    code.AppendLine("}");
    return code.ToString();
}

static string Bs(string name, string ns) => $$"""
    using CA.DAL;

    namespace {{ns}};

    /// <summary>Business rules for {{name}}.</summary>
    public static partial class BS_{{name}}
    {
        /// <summary>CRUD hooks for {{name}}.</summary>
        public static readonly CrudHooks<{{name}}Dto> Hooks = new();
    }

    """.ReplaceLineEndings();

static (string? Type, bool IsReference) Map(string sqlType) => sqlType switch
{
    "int" => ("int", false),
    "bigint" => ("long", false),
    "smallint" => ("short", false),
    "tinyint" => ("byte", false),
    "bit" => ("bool", false),
    "decimal" or "numeric" or "money" or "smallmoney" => ("decimal", false),
    "float" => ("double", false),
    "real" => ("float", false),
    "date" or "datetime" or "datetime2" or "smalldatetime" => ("DateTime", false),
    "datetimeoffset" => ("DateTimeOffset", false),
    "time" => ("TimeSpan", false),
    "uniqueidentifier" => ("Guid", false),
    "char" or "varchar" or "nchar" or "nvarchar" or "text" or "ntext" or "xml" or "sysname" => ("string", true),
    "binary" or "varbinary" or "image" or "timestamp" => ("byte[]", true),
    _ => (null, false)
};

internal sealed record Column(string Name, string Type, short MaxLength, bool Nullable, bool Computed, bool HasDefault, string? Description, bool Identity);

partial class Program
{
    private static readonly HashSet<string> Keywords =
    [
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
        "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
        "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected",
        "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string",
        "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
        "using", "virtual", "void", "volatile", "while"
    ];
}
