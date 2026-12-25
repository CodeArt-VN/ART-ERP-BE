using ART.ERP.TenantManagement.Auth;
using Microsoft.Data.SqlClient;

namespace ART.ERP.TenantManagement.Data;

public sealed class CatalogStore
{
    private readonly CatalogSql _sql;

    public CatalogStore(CatalogSql sql)
    {
        _sql = sql;
    }

    public ClientKeyGrant? FindActiveKey(string clientKey)
    {
        var hash = ClientKeyHasher.Hash(clientKey);
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT k.Id, k.TenantId, k.Status, k.ExpireDate, t.Status AS TenantStatus, t.Code
FROM dbo.TenantClientKey k
INNER JOIN dbo.Tenant t ON t.Id = k.TenantId
WHERE k.KeyHash = @hash AND k.IsDeleted = 0 AND t.IsDeleted = 0";
        cmd.Parameters.AddWithValue("@hash", hash);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new ClientKeyGrant
        {
            Id = reader.GetInt32(0),
            TenantId = reader.GetInt32(1),
            Status = reader.GetByte(2),
            ExpireDate = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
            TenantStatus = reader.GetByte(4),
            TenantCode = reader.GetString(5)
        };
    }

    public ClientKeyGrant? FindKeyById(int id)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT k.Id, k.TenantId, k.Status, k.ExpireDate, t.Status AS TenantStatus, t.Code
FROM dbo.TenantClientKey k
INNER JOIN dbo.Tenant t ON t.Id = k.TenantId
WHERE k.Id = @id AND k.IsDeleted = 0 AND t.IsDeleted = 0";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new ClientKeyGrant
        {
            Id = reader.GetInt32(0),
            TenantId = reader.GetInt32(1),
            Status = reader.GetByte(2),
            ExpireDate = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
            TenantStatus = reader.GetByte(4),
            TenantCode = reader.GetString(5)
        };
    }

    public bool HasLiveSubscription(int tenantId)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT TOP 1 1
FROM dbo.TenantSubscription
WHERE TenantId = @id AND IsDeleted = 0 AND Status IN (1, 2, 3)
  AND (EndDate IS NULL OR EndDate >= SYSUTCDATETIME())";
        cmd.Parameters.AddWithValue("@id", tenantId);
        return cmd.ExecuteScalar() != null;
    }

    public void TouchKey(int id)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE dbo.TenantClientKey SET LastUsedDate = SYSUTCDATETIME(), ModifiedDate = SYSUTCDATETIME() WHERE Id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public bool CanManage(ClientKeyGrant grant)
    {
        if (grant.Status != 1 || grant.TenantStatus != 1)
        {
            return false;
        }

        if (grant.ExpireDate.HasValue && grant.ExpireDate.Value < DateTime.UtcNow)
        {
            return false;
        }

        return HasLiveSubscription(grant.TenantId);
    }
}

public sealed class ClientKeyGrant
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public byte Status { get; set; }
    public DateTime? ExpireDate { get; set; }
    public byte TenantStatus { get; set; }
    public string TenantCode { get; set; } = string.Empty;
}
