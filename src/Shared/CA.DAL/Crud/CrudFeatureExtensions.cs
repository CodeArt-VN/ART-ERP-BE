using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using Microsoft.AspNetCore.Routing;

namespace CA.DAL;

/// <summary>Discovers and registers CRUD endpoints for every domain of a service.</summary>
public static class CrudFeatureExtensions
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly MethodInfo MapCrudMethod = typeof(CrudEndpointExtensions).GetMethod(nameof(CrudEndpointExtensions.MapCrud))!;

    /// <summary>
    /// Maps <c>&lt;routePrefix&gt;/&lt;Domain&gt;</c> for each namespace <c>&lt;featuresNamespace&gt;.&lt;Domain&gt;</c>
    /// that has a <c>[Table]</c> <c>&lt;Domain&gt;Dto</c> and <c>BS_&lt;Domain&gt;.Hooks</c>.
    /// </summary>
    /// <param name="app">Route builder.</param>
    /// <param name="assembly">Service assembly.</param>
    /// <param name="featuresNamespace">Root features namespace, for example <c>CA.PM.Features</c>.</param>
    /// <param name="routePrefix">Route prefix, for example <c>/api/v1/PM</c>.</param>
    /// <returns>The mapped base routes.</returns>
    public static IReadOnlyList<string> MapCrudFeatures(
        this IEndpointRouteBuilder app,
        Assembly assembly,
        string featuresNamespace,
        string routePrefix)
    {
        var prefix = featuresNamespace + ".";
        var routes = new List<string>();
        var domains = assembly.GetTypes()
            .Where(t => t.Namespace is { } ns && ns.StartsWith(prefix, StringComparison.Ordinal) && !ns[prefix.Length..].Contains('.'))
            .GroupBy(t => t.Namespace![prefix.Length..], StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal);

        foreach (var group in domains)
        {
            var domain = group.Key;
            var types = group.Where(t => !t.IsNested).ToDictionary(t => t.Name, StringComparer.Ordinal);
            types.TryGetValue($"{domain}Dto", out var dto);
            types.TryGetValue($"BS_{domain}", out var bs);

            foreach (var type in group)
            {
                foreach (var member in HookMembers(type))
                {
                    if (type != bs || member.Name != "Hooks")
                    {
                        throw new InvalidOperationException($"{type.FullName}.{member.Name} must be declared as BS_{domain}.Hooks.");
                    }
                }
            }

            var hooksMember = bs is null ? null : HookMembers(bs).FirstOrDefault();
            var isTable = dto?.GetCustomAttribute<TableAttribute>() is not null;
            if (hooksMember is null && !isTable) continue;

            if (!isTable)
            {
                throw new InvalidOperationException($"BS_{domain}.Hooks needs a [Table] class named {domain}Dto in {prefix}{domain}.");
            }

            if (hooksMember is null)
            {
                throw new InvalidOperationException($"{domain}Dto needs a static BS_{domain}.Hooks of type CrudHooks<{domain}Dto>.");
            }

            var (hooksType, hooks) = hooksMember switch
            {
                FieldInfo field => (field.FieldType, field.GetValue(null)),
                PropertyInfo property => (property.PropertyType, property.GetValue(null)),
                _ => (typeof(object), null)
            };

            if (hooksType != typeof(CrudHooks<>).MakeGenericType(dto!) || hooks is null)
            {
                throw new InvalidOperationException($"BS_{domain}.Hooks must be a non-null CrudHooks<{domain}Dto>.");
            }

            var route = $"{routePrefix.TrimEnd('/')}/{domain}";
            MapCrudMethod.MakeGenericMethod(dto!).Invoke(null, BindingFlags.DoNotWrapExceptions, null, [app, route, hooks], null);
            routes.Add(route);
        }

        return routes;
    }

    private static IEnumerable<MemberInfo> HookMembers(Type type)
    {
        foreach (var field in type.GetFields(Members))
        {
            if (IsHooks(field.FieldType) && !field.Name.StartsWith('<')) yield return field;
        }

        foreach (var property in type.GetProperties(Members))
        {
            if (IsHooks(property.PropertyType)) yield return property;
        }
    }

    private static bool IsHooks(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(CrudHooks<>);
}
