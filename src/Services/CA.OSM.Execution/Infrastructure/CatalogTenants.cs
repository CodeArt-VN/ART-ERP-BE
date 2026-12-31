using Microsoft.Data.SqlClient;

namespace CA.OSM.Execution.Infrastructure;

/// <summary>Reads active tenant ids from the Catalog database.</summary>
public sealed class CatalogTenants
{
    private readonly string? _catalog;

    /// <summary>Creates the reader from <c>ConnectionStrings:Catalog</c>.</summary>
    /// <param name="configuration">Application configuration.</param>
    public CatalogTenants(IConfiguration configuration)
        => _catalog = configuration.GetConnectionString("Catalog") ?? configuration.GetConnectionString("TenantManagement");

    /// <summary>Returns active tenant ids that have an active Catalog database mapping.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Active tenant ids as strings.</returns>
    public async Task<IReadOnlyList<string>> ListActiveAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_catalog)) return [];

        await using var connection = new SqlConnection(_catalog);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT t.Id
            FROM dbo.Tenant t
            INNER JOIN dbo.TenantDatabase d ON d.TenantId = t.Id AND d.Status = 1
            WHERE t.IsDeleted = 0 AND t.Status = 1
            ORDER BY t.Id
            """;
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            ids.Add(reader.GetInt32(0).ToString());
        return ids;
    }
}
