namespace CA.DAL;

/// <summary>
/// Overrides how a DTO property is exposed to the query builder and to writes.
/// Unset flags are inferred from the property type and name.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class QueryFieldAttribute : Attribute
{
    private bool? _hidden;
    private bool? _readOnly;
    private bool? _search;
    private bool? _canFilter;
    private bool? _canSort;
    private bool? _canGroup;
    private bool? _canAggregate;

    /// <summary>Display label returned by the schema endpoint.</summary>
    public string? Label { get; set; }

    /// <summary>Hides the field from the schema, queries and writes. <c>TenantId</c> and <c>IsDeleted</c> are hidden by default.</summary>
    public bool Hidden { get => _hidden ?? false; set => _hidden = value; }

    /// <summary>Prevents clients from writing the field.</summary>
    public bool ReadOnly { get => _readOnly ?? false; set => _readOnly = value; }

    /// <summary>Includes the field in <c>Keyword</c> search. Defaults to <c>Code</c> and <c>Name</c>.</summary>
    public bool Search { get => _search ?? false; set => _search = value; }

    /// <summary>Allows filtering on the field.</summary>
    public bool CanFilter { get => _canFilter ?? true; set => _canFilter = value; }

    /// <summary>Allows sorting on the field.</summary>
    public bool CanSort { get => _canSort ?? true; set => _canSort = value; }

    /// <summary>Allows grouping by the field.</summary>
    public bool CanGroup { get => _canGroup ?? true; set => _canGroup = value; }

    /// <summary>Allows aggregating the field.</summary>
    public bool CanAggregate { get => _canAggregate ?? false; set => _canAggregate = value; }

    internal bool? HiddenValue => _hidden;
    internal bool? ReadOnlyValue => _readOnly;
    internal bool? SearchValue => _search;
    internal bool? CanFilterValue => _canFilter;
    internal bool? CanSortValue => _canSort;
    internal bool? CanGroupValue => _canGroup;
    internal bool? CanAggregateValue => _canAggregate;
}

/// <summary>
/// Read-only field computed by a fixed SQL expression. The base table is aliased <c>t</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ComputedFieldAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="expression">Trusted SQL expression, for example <c>t.[Price] * t.[Qty]</c>.</param>
    public ComputedFieldAttribute(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        Expression = expression;
    }

    /// <summary>SQL expression.</summary>
    public string Expression { get; }
}
