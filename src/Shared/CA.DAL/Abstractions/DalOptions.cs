namespace CA.DAL;

/// <summary>
/// Runtime options for <c>CA.DAL</c>. Bound from configuration section <c>Dal</c>.
/// </summary>
public sealed class DalOptions
{
    /// <summary>Queries at or above this duration are logged as warnings.</summary>
    public int SlowQueryMs { get; set; } = 500;

    /// <summary>ADO.NET command timeout in seconds.</summary>
    public int CommandTimeoutSeconds { get; set; } = 30;

    /// <summary>Rows copied per <c>SqlBulkCopy</c> window so the source is not fully buffered.</summary>
    public int BulkChunkSize { get; set; } = 10000;

    /// <summary>Minutes to cache a resolved tenant connection string.</summary>
    public int TenantCacheMinutes { get; set; } = 5;

    /// <summary>Per-tenant pool cap. Applied when greater than zero.</summary>
    public int MaxPoolSize { get; set; } = 50;
}
