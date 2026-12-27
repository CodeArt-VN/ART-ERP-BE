namespace CA.DAL;

/// <summary>Database role used to route a tenant connection.</summary>
public enum DbRole
{
    /// <summary>Read-write primary. Used for writes, transactions, and consistent reads.</summary>
    Primary = 0,

    /// <summary>Read replica. Used for reports and heavy lists that tolerate replication lag.</summary>
    ReadOnly = 1
}
