namespace CA.DAL;

/// <summary>
/// Runtime options for <c>CA.DAL</c>. Bound from configuration section <c>Dal</c>.
/// </summary>
public sealed class DalOptions
{
    /// <summary>Queries slower than this duration are logged as warnings.</summary>
    public int SlowQueryMs { get; set; } = 500;

    /// <summary>Default command timeout in seconds for regular queries.</summary>
    public int CommandTimeoutSeconds { get; set; } = 30;

    /// <summary>Default command timeout in seconds for <see cref="DbRole.ReadOnly"/> queries.</summary>
    public int ReportCommandTimeoutSeconds { get; set; } = 60;

    /// <summary>Default command timeout in seconds for bulk operations.</summary>
    public int BulkCommandTimeoutSeconds { get; set; } = 120;

    /// <summary>Upper bound for the <c>SqlBulkCopy</c> batch size.</summary>
    public int BulkChunkSize { get; set; } = 10000;

    /// <summary>Minutes to cache resolved tenant routing information.</summary>
    public int TenantCacheMinutes { get; set; } = 2;

    /// <summary>Maximum number of tenant routes kept in memory.</summary>
    public int TenantCacheMaxEntries { get; set; } = 10000;

    /// <summary>Per-tenant pool cap for the primary role.</summary>
    public int MaxPoolSize { get; set; } = 30;

    /// <summary>Per-tenant pool cap for the read-only role.</summary>
    public int ReadOnlyMaxPoolSize { get; set; } = 15;

    /// <summary>Seconds to wait when opening a connection.</summary>
    public int ConnectTimeoutSeconds { get; set; } = 5;

    /// <summary>Replica server used for every tenant without a specific mapping.</summary>
    public string? ReadOnlyServer { get; set; }

    /// <summary>Maps a primary server name to its read replica server name.</summary>
    public Dictionary<string, string> ReadOnlyServers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Adds <c>ApplicationIntent=ReadOnly</c> on the primary server when no replica is mapped,
    /// for Always On availability group listeners.
    /// </summary>
    public bool UseReadOnlyIntent { get; set; }

    /// <summary>Default lifetime in seconds for cached query results.</summary>
    public int QueryCacheSeconds { get; set; } = 300;

    /// <summary>Maximum number of cached query results across all tenants.</summary>
    public int QueryCacheMaxEntries { get; set; } = 20000;

    /// <summary>Maximum nesting depth of a filter tree.</summary>
    public int MaxFilterDepth { get; set; } = 5;

    /// <summary>Maximum number of conditions in one filter tree.</summary>
    public int MaxFilterConditions { get; set; } = 100;

    /// <summary>Maximum number of values in one <c>IN</c> condition.</summary>
    public int MaxInValues { get; set; } = 2000;

    /// <summary>Page size used when <c>Take</c> is omitted.</summary>
    public int DefaultTake { get; set; } = 200;

    /// <summary>Largest page size. Larger requests are clamped to this value.</summary>
    public int MaxTake { get; set; } = 50000;

    /// <summary>Maximum number of ids in one batch delete or disable call.</summary>
    public int MaxBatchIds { get; set; } = 10000;

    /// <summary>Logs who changed which fields after a CRUD update commits.</summary>
    public bool LogChanges { get; set; } = true;
}
