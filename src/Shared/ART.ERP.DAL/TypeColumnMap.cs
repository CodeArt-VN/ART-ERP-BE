using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Reflection;

namespace ART.ERP.DAL;

/// <summary>
/// Cached column map and compiled getters for a CLR type.
/// </summary>
internal sealed class TypeColumnMap
{
    private static readonly ConcurrentDictionary<Type, TypeColumnMap> Cache = new();

    private TypeColumnMap(string[] columnNames, Func<object, object?>[] getters, Type[] fieldTypes)
    {
        ColumnNames = columnNames;
        Getters = getters;
        FieldTypes = fieldTypes;
    }

    public string[] ColumnNames { get; }

    public Func<object, object?>[] Getters { get; }

    public Type[] FieldTypes { get; }

    public static TypeColumnMap For(Type type, string[]? columns)
    {
        var map = Cache.GetOrAdd(type, Build);
        if (columns is null || columns.Length == 0)
        {
            return map;
        }

        return map.Select(columns);
    }

    public TypeColumnMap Select(string[] columns)
    {
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        var names = new string[columns.Length];
        var getters = new Func<object, object?>[columns.Length];
        var types = new Type[columns.Length];

        for (var i = 0; i < columns.Length; i++)
        {
            var requested = columns[i];
            var index = Array.FindIndex(ColumnNames, n => string.Equals(n, requested, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                throw new ArgumentException($"Column '{requested}' is not mapped on the source type.");
            }

            names[i] = ColumnNames[index];
            getters[i] = Getters[index];
            types[i] = FieldTypes[index];
        }

        return new TypeColumnMap(names, getters, types);
    }

    public int IndexOf(string columnName)
    {
        var index = Array.FindIndex(ColumnNames, n => string.Equals(n, columnName, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new ArgumentException($"Column '{columnName}' is not mapped on the source type.");
        }

        return index;
    }

    private static TypeColumnMap Build(Type type)
    {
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
        var getters = new Func<object, object?>[properties.Length];
        var types = new Type[properties.Length];

        for (var i = 0; i < properties.Length; i++)
        {
            var property = properties[i];
            names[i] = property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name;
            getters[i] = CompileGetter(type, property);
            types[i] = property.PropertyType;
        }

        return new TypeColumnMap(names, getters, types);
    }

    private static Func<object, object?> CompileGetter(Type type, PropertyInfo property)
    {
        var instance = Expression.Parameter(typeof(object), "instance");
        var typed = Expression.Convert(instance, type);
        Expression body = Expression.Property(typed, property);
        if (property.PropertyType.IsValueType)
        {
            body = Expression.Convert(body, typeof(object));
        }

        return Expression.Lambda<Func<object, object?>>(body, instance).Compile();
    }
}
