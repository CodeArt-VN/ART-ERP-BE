using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Reflection;

namespace CA.DAL;

/// <summary>
/// Cached column map and compiled getters for a CLR type. Per-row access does not use reflection.
/// </summary>
internal static class TypeColumnMap
{
    public static TypeColumnMap<T> For<T>(string[]? columns)
    {
        var map = TypeColumnMapCache<T>.Value;
        if (columns is null || columns.Length == 0)
        {
            return map;
        }

        return map.Select(columns);
    }
}

internal static class TypeColumnMapCache<T>
{
    public static readonly TypeColumnMap<T> Value = TypeColumnMap<T>.Build();
}

internal sealed class TypeColumnMap<T>
{
    private TypeColumnMap(string[] columnNames, Func<T, object?>[] getters, Type[] fieldTypes)
    {
        ColumnNames = columnNames;
        Getters = getters;
        FieldTypes = fieldTypes;
        Ordinals = new Dictionary<string, int>(columnNames.Length, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < columnNames.Length; i++)
        {
            Ordinals[columnNames[i]] = i;
        }
    }

    public string[] ColumnNames { get; }

    public Func<T, object?>[] Getters { get; }

    public Type[] FieldTypes { get; }

    public Dictionary<string, int> Ordinals { get; }

    public TypeColumnMap<T> Select(string[] columns)
    {
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        var names = new string[columns.Length];
        var getters = new Func<T, object?>[columns.Length];
        var types = new Type[columns.Length];

        for (var i = 0; i < columns.Length; i++)
        {
            var index = IndexOf(columns[i]);
            names[i] = ColumnNames[index];
            getters[i] = Getters[index];
            types[i] = FieldTypes[index];
        }

        return new TypeColumnMap<T>(names, getters, types);
    }

    public int IndexOf(string columnName)
    {
        if (!Ordinals.TryGetValue(columnName, out var index))
        {
            throw new ArgumentException($"Column '{columnName}' is not mapped on the source type.");
        }

        return index;
    }

    internal static TypeColumnMap<T> Build()
    {
        var type = typeof(T);
        var properties = type
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Where(p => p.GetCustomAttribute<NotMappedAttribute>() is null)
            .ToArray();

        if (properties.Length == 0)
        {
            throw new InvalidOperationException($"Type '{type.Name}' has no readable public properties.");
        }

        var names = new string[properties.Length];
        var getters = new Func<T, object?>[properties.Length];
        var types = new Type[properties.Length];

        for (var i = 0; i < properties.Length; i++)
        {
            var property = properties[i];
            names[i] = property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name;
            getters[i] = CompileGetter(property);
            types[i] = property.PropertyType;
        }

        return new TypeColumnMap<T>(names, getters, types);
    }

    private static Func<T, object?> CompileGetter(PropertyInfo property)
    {
        var instance = Expression.Parameter(typeof(T), "instance");
        Expression body = Expression.Property(instance, property);
        if (property.PropertyType.IsValueType)
        {
            body = Expression.Convert(body, typeof(object));
        }

        return Expression.Lambda<Func<T, object?>>(body, instance).Compile();
    }
}
