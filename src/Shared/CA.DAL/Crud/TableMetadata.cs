using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq.Expressions;
using System.Reflection;

namespace CA.DAL;

/// <summary>Normalized field types exposed to the query builder.</summary>
public enum FieldType
{
    /// <summary>Text.</summary>
    String,
    /// <summary>Integer.</summary>
    Int,
    /// <summary>Decimal or floating point.</summary>
    Decimal,
    /// <summary>Boolean.</summary>
    Bool,
    /// <summary>Date only.</summary>
    Date,
    /// <summary>Date and time.</summary>
    DateTime,
    /// <summary>Time of day.</summary>
    Time,
    /// <summary>GUID.</summary>
    Guid,
    /// <summary>Binary data.</summary>
    Binary
}

/// <summary>Metadata of one mapped DTO property.</summary>
public sealed class FieldMetadata
{
    internal FieldMetadata(PropertyInfo property, string column, string sql, bool computed)
    {
        Property = property;
        Name = property.Name;
        Column = column;
        Sql = sql;
        IsComputed = computed;
        ClrType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        IsNullable = !property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null;
        Type = ResolveType(property);
        DbType = ResolveDbType(ClrType);
        Validators = property.GetCustomAttributes<ValidationAttribute>(true).ToArray();
        Getter = CompileGetter(property);
        Setter = property.CanWrite ? CompileSetter(property) : null;
    }

    /// <summary>Public name used by clients.</summary>
    public string Name { get; }

    /// <summary>Database column name.</summary>
    public string Column { get; }

    /// <summary>Display label.</summary>
    public string Label { get; internal set; } = string.Empty;

    /// <summary>Normalized type.</summary>
    public FieldType Type { get; }

    /// <summary>Underlying CLR type.</summary>
    public Type ClrType { get; }

    /// <summary>Whether the CLR property accepts null.</summary>
    public bool IsNullable { get; }

    /// <summary>Whether the field is computed.</summary>
    public bool IsComputed { get; }

    /// <summary>Whether the field is hidden from clients.</summary>
    public bool Hidden { get; internal set; }

    /// <summary>Whether clients can write the field.</summary>
    public bool Writable { get; internal set; }

    /// <summary>Whether <c>Keyword</c> searches the field.</summary>
    public bool Search { get; internal set; }

    /// <summary>Whether filtering is allowed.</summary>
    public bool CanFilter { get; internal set; }

    /// <summary>Whether sorting is allowed.</summary>
    public bool CanSort { get; internal set; }

    /// <summary>Whether grouping is allowed.</summary>
    public bool CanGroup { get; internal set; }

    /// <summary>Whether aggregation is allowed.</summary>
    public bool CanAggregate { get; internal set; }

    internal PropertyInfo Property { get; }
    internal string Sql { get; }
    internal string QuotedColumn => SqlIdentifier.QuotePart(Column);
    internal DbType DbType { get; }
    internal ValidationAttribute[] Validators { get; }
    internal Func<object, object?> Getter { get; }
    internal Action<object, object?>? Setter { get; }

    internal object? Get(object target) => Getter(target);

    internal void Set(object target, object? value)
    {
        if (Setter is null)
        {
            throw new InvalidOperationException($"Property '{Name}' has no setter.");
        }

        Setter(target, value);
    }

    private static FieldType ResolveType(PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type.IsEnum) return FieldType.Int;
        if (type == typeof(string) || type == typeof(char)) return FieldType.String;
        if (type == typeof(bool)) return FieldType.Bool;
        if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long)) return FieldType.Int;
        if (type == typeof(decimal) || type == typeof(double) || type == typeof(float)) return FieldType.Decimal;
        if (type == typeof(DateOnly)) return FieldType.Date;
        if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
        {
            var columnType = property.GetCustomAttribute<ColumnAttribute>()?.TypeName;
            return string.Equals(columnType, "date", StringComparison.OrdinalIgnoreCase) ? FieldType.Date : FieldType.DateTime;
        }
        if (type == typeof(TimeSpan) || type == typeof(TimeOnly)) return FieldType.Time;
        if (type == typeof(Guid)) return FieldType.Guid;
        if (type == typeof(byte[])) return FieldType.Binary;
        throw new InvalidOperationException(
            $"Property '{property.DeclaringType?.Name}.{property.Name}' has unsupported type '{type.Name}'. Mark it [NotMapped].");
    }

    private static DbType ResolveDbType(Type type)
    {
        if (type.IsEnum) type = Enum.GetUnderlyingType(type);
        if (type == typeof(string) || type == typeof(char)) return DbType.String;
        if (type == typeof(bool)) return DbType.Boolean;
        if (type == typeof(byte)) return DbType.Byte;
        if (type == typeof(sbyte) || type == typeof(short)) return DbType.Int16;
        if (type == typeof(ushort) || type == typeof(int)) return DbType.Int32;
        if (type == typeof(uint) || type == typeof(long)) return DbType.Int64;
        if (type == typeof(decimal)) return DbType.Decimal;
        if (type == typeof(double)) return DbType.Double;
        if (type == typeof(float)) return DbType.Single;
        if (type == typeof(DateOnly)) return DbType.Date;
        if (type == typeof(DateTime)) return DbType.DateTime2;
        if (type == typeof(DateTimeOffset)) return DbType.DateTimeOffset;
        if (type == typeof(TimeSpan) || type == typeof(TimeOnly)) return DbType.Time;
        if (type == typeof(Guid)) return DbType.Guid;
        return DbType.Binary;
    }

    private static Func<object, object?> CompileGetter(PropertyInfo property)
    {
        var target = Expression.Parameter(typeof(object), "target");
        var body = Expression.Convert(Expression.Property(Expression.Convert(target, property.DeclaringType!), property), typeof(object));
        return Expression.Lambda<Func<object, object?>>(body, target).Compile();
    }

    private static Action<object, object?> CompileSetter(PropertyInfo property)
    {
        var target = Expression.Parameter(typeof(object), "target");
        var value = Expression.Parameter(typeof(object), "value");
        var body = Expression.Call(
            Expression.Convert(target, property.DeclaringType!),
            property.SetMethod!,
            Expression.Convert(value, property.PropertyType));
        return Expression.Lambda<Action<object, object?>>(body, target, value).Compile();
    }
}

/// <summary>Cached table metadata for a DTO type.</summary>
/// <typeparam name="T">DTO type marked with <see cref="TableAttribute"/>.</typeparam>
public sealed class TableMetadata<T> where T : class, new()
{
    private static readonly Lazy<TableMetadata<T>> Cache = new(() => new TableMetadata<T>());

    private static readonly HashSet<string> SystemColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate", "IsDeleted", "IsDisabled", "TenantId"
    };

    private readonly Dictionary<string, FieldMetadata> _byName;

    private TableMetadata()
    {
        var type = typeof(T);
        var table = type.GetCustomAttribute<TableAttribute>()
            ?? throw new InvalidOperationException($"Type '{type.Name}' needs a [Table] attribute.");
        TableName = string.IsNullOrWhiteSpace(table.Schema) ? table.Name : $"{table.Schema}.{table.Name}";
        QuotedTable = SqlIdentifier.Quote(TableName);

        var fields = new List<FieldMetadata>();
        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<NotMappedAttribute>() is not null)
            {
                continue;
            }

            var computed = property.GetCustomAttribute<ComputedFieldAttribute>();
            FieldMetadata field;
            if (computed is not null)
            {
                field = new FieldMetadata(property, property.Name, $"({computed.Expression})", computed: true);
            }
            else
            {
                var column = property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name;
                field = new FieldMetadata(property, column, $"t.{SqlIdentifier.QuotePart(column)}", computed: false);
            }

            Configure(field, property.GetCustomAttribute<QueryFieldAttribute>());
            fields.Add(field);
        }

        Fields = fields;
        _byName = fields.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        Id = System("Id") ?? throw new InvalidOperationException($"Type '{type.Name}' needs an Id property.");
        if (Id.ClrType != typeof(int))
        {
            throw new InvalidOperationException($"Type '{type.Name}' must use an int Id.");
        }

        CreatedBy = System("CreatedBy");
        CreatedDate = System("CreatedDate");
        ModifiedBy = System("ModifiedBy");
        ModifiedDate = System("ModifiedDate");
        IsDeleted = System("IsDeleted");
        IsDisabled = System("IsDisabled");
        TenantId = System("TenantId");
        Sort = System("Sort");

        WritableFields = fields.Where(f => f.Writable).ToArray();
        var explicitSearch = fields.Any(f => f.Property.GetCustomAttribute<QueryFieldAttribute>()?.SearchValue == true);
        if (explicitSearch)
        {
            foreach (var field in fields)
            {
                field.Search = field.Type == FieldType.String
                    && field.Property.GetCustomAttribute<QueryFieldAttribute>()?.SearchValue == true;
            }
        }

        SearchFields = fields.Where(f => f.Search && !f.Hidden).ToArray();

        var selected = fields.Where(f => f != TenantId && !(f.Hidden && f != IsDeleted));
        SelectList = string.Join(", ", selected.Select(f =>
            !f.IsComputed && string.Equals(f.Column, f.Name, StringComparison.Ordinal)
                ? f.Sql
                : $"{f.Sql} AS {SqlIdentifier.QuotePart(f.Name)}"));
        From = $"{QuotedTable} AS t";
        SelectFrom = $"SELECT {SelectList} FROM {From}";
    }

    /// <summary>Cached metadata instance.</summary>
    public static TableMetadata<T> Instance => Cache.Value;

    /// <summary>Table name.</summary>
    public string TableName { get; }

    /// <summary>All mapped fields.</summary>
    public IReadOnlyList<FieldMetadata> Fields { get; }

    internal string QuotedTable { get; }
    internal string SelectList { get; }
    internal string From { get; }
    internal string SelectFrom { get; }
    internal FieldMetadata Id { get; }
    internal FieldMetadata? CreatedBy { get; }
    internal FieldMetadata? CreatedDate { get; }
    internal FieldMetadata? ModifiedBy { get; }
    internal FieldMetadata? ModifiedDate { get; }
    internal FieldMetadata? IsDeleted { get; }
    internal FieldMetadata? IsDisabled { get; }
    internal FieldMetadata? TenantId { get; }
    internal FieldMetadata? Sort { get; }
    internal FieldMetadata[] WritableFields { get; }
    internal FieldMetadata[] SearchFields { get; }

    /// <summary>Finds a field by its public name, ignoring case.</summary>
    /// <param name="name">Public field name.</param>
    /// <returns>The field or null.</returns>
    public FieldMetadata? Find(string? name)
        => name is not null && _byName.TryGetValue(name.Trim(), out var field) ? field : null;

    private FieldMetadata? System(string column)
        => Fields.FirstOrDefault(f => !f.IsComputed && string.Equals(f.Column, column, StringComparison.OrdinalIgnoreCase));

    private static void Configure(FieldMetadata field, QueryFieldAttribute? attr)
    {
        var column = field.Column;
        var isSystem = !field.IsComputed && SystemColumns.Contains(column);
        var isTenant = !field.IsComputed && column.Equals("TenantId", StringComparison.OrdinalIgnoreCase);
        var isDeleted = !field.IsComputed && column.Equals("IsDeleted", StringComparison.OrdinalIgnoreCase);
        var binary = field.Type == FieldType.Binary;

        field.Label = attr?.Label ?? field.Name;
        field.Hidden = isTenant || (attr?.HiddenValue ?? isDeleted);
        field.Writable = !isSystem && !field.IsComputed && !field.Hidden && field.Setter is not null && !(attr?.ReadOnlyValue ?? false);
        field.CanFilter = !binary && (attr?.CanFilterValue ?? true);
        field.CanSort = !binary && (attr?.CanSortValue ?? true);
        field.CanGroup = !binary && (attr?.CanGroupValue ?? true);
        field.CanAggregate = !binary && (attr?.CanAggregateValue ?? true);
        field.Search = field.Type == FieldType.String
            && (attr?.SearchValue ?? (column.Equals("Code", StringComparison.OrdinalIgnoreCase) || column.Equals("Name", StringComparison.OrdinalIgnoreCase)));
    }
}
