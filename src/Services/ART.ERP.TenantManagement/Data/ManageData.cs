using System.Data;
using System.Text.Json;
using ART.ERP.TenantManagement.Auth;
using Microsoft.Data.SqlClient;

namespace ART.ERP.TenantManagement.Data;

public sealed class ManageData
{
    private static readonly HttpClient DnsHttp = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly CatalogSql _sql;

    public ManageData(CatalogSql sql)
    {
        _sql = sql;
    }

    public List<Dictionary<string, object?>> ListTenants(string? keyword, string? status, string? plan)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT t.Id, t.Code, t.Name, t.Subdomain, t.Status, t.TimeZone, t.Remark,
       t.CreatedBy, t.CreatedDate, t.ModifiedBy, t.ModifiedDate,
       p.Code AS PlanCode, p.Name AS PlanName, s.SeatCount, u.ActiveUserCount,
       d.DatabaseName
FROM dbo.Tenant t
LEFT JOIN dbo.vw_TenantLiveSubscription s ON s.TenantId = t.Id
LEFT JOIN dbo.SubscriptionPlan p ON p.Id = s.PlanId
LEFT JOIN dbo.TenantUsage u ON u.TenantId = t.Id
LEFT JOIN dbo.TenantDatabase d ON d.TenantId = t.Id AND d.Status = 1
WHERE t.IsDeleted = 0
  AND (@keyword IS NULL OR t.Code LIKE '%' + @keyword + '%' OR t.Name LIKE '%' + @keyword + '%')
  AND (@status IS NULL OR t.Status = @status)
  AND (@plan IS NULL OR p.Code = @plan)
ORDER BY t.Id DESC";
        cmd.Parameters.AddWithValue("@keyword", string.IsNullOrWhiteSpace(keyword) ? DBNull.Value : keyword);
        cmd.Parameters.AddWithValue("@status", ParseByte(status));
        cmd.Parameters.AddWithValue("@plan", string.IsNullOrWhiteSpace(plan) ? DBNull.Value : plan);
        return ReadRows(cmd);
    }

    public Dictionary<string, object?>? GetTenant(int id)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT t.Id, t.Code, t.Name, t.Subdomain, t.Status, t.TimeZone, t.Remark,
       t.CreatedBy, t.CreatedDate, t.ModifiedBy, t.ModifiedDate
FROM dbo.Tenant t
WHERE t.Id = @id AND t.IsDeleted = 0";
        cmd.Parameters.AddWithValue("@id", id);
        var rows = ReadRows(cmd);
        if (rows.Count == 0)
        {
            return null;
        }

        var item = rows[0];
        EnsureHostSchema(conn);
        item["Databases"] = Query(conn, "SELECT Id, TenantId, ServerName, DatabaseName, AuthMode, Status FROM dbo.TenantDatabase WHERE TenantId = @id", id);
        item["Hosts"] = ListHosts(conn, id);
        item["Subscriptions"] = Query(conn, @"
SELECT s.Id, s.TenantId, s.PlanId, p.Code AS PlanCode, p.Name AS PlanName, s.Status, s.SeatCount, s.StartDate, s.EndDate, s.TrialEndDate, s.AutoRenew
FROM dbo.TenantSubscription s
INNER JOIN dbo.SubscriptionPlan p ON p.Id = s.PlanId
WHERE s.TenantId = @id AND s.IsDeleted = 0
ORDER BY s.Id DESC", id);
        item["Modules"] = Query(conn, @"
SELECT m.Id, m.Code, m.Name, CAST(ISNULL(tm.IsEnabled, 0) AS bit) AS IsEnabled, tm.Source, tm.ExpireDate
FROM dbo.Module m
LEFT JOIN dbo.TenantModule tm ON tm.ModuleId = m.Id AND tm.TenantId = @id
WHERE m.IsActive = 1
ORDER BY m.Sort, m.Id", id);
        item["Usage"] = Query(conn, "SELECT TenantId, ActiveUserCount, StorageUsedMb, UpdatedDate FROM dbo.TenantUsage WHERE TenantId = @id", id).FirstOrDefault();
        item["ClientKeys"] = ListClientKeys(id);
        item["Audit"] = Query(conn, @"
SELECT TOP 100 Id, TenantId, SubscriptionId, Action, OldPlanId, NewPlanId, OldSeatCount, NewSeatCount, ChangedBy, ChangedAt, Remark
FROM dbo.SubscriptionAuditLog WHERE TenantId = @id ORDER BY Id DESC", id);
        return item;
    }

    public Dictionary<string, object?> SaveTenant(Dictionary<string, object?> body, string user)
    {
        var id = ToInt(body, "Id");
        using var conn = _sql.OpenCatalog();
        if (id <= 0)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
INSERT INTO dbo.Tenant (Code, Name, Subdomain, Status, TimeZone, Remark, CreatedBy, ModifiedBy)
OUTPUT INSERTED.Id
VALUES (@code, @name, @sub, 1, @tz, @remark, @user, @user)";
            cmd.Parameters.AddWithValue("@code", ToStr(body, "Code"));
            cmd.Parameters.AddWithValue("@name", ToStr(body, "Name"));
            cmd.Parameters.AddWithValue("@sub", NullIfEmpty(ToStr(body, "Subdomain")));
            cmd.Parameters.AddWithValue("@tz", string.IsNullOrWhiteSpace(ToStr(body, "TimeZone")) ? "SE Asia Standard Time" : ToStr(body, "TimeZone"));
            cmd.Parameters.AddWithValue("@remark", NullIfEmpty(ToStr(body, "Remark")));
            cmd.Parameters.AddWithValue("@user", user);
            id = Convert.ToInt32(cmd.ExecuteScalar());
            ProvisionTenant(conn, id, ToStr(body, "Code"), ToInt(body, "PlanId"), ToInt(body, "SeatCount"), user);
        }
        else
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
UPDATE dbo.Tenant
SET Name = @name, Subdomain = @sub, TimeZone = @tz, Remark = @remark, Status = @status,
    ModifiedBy = @user, ModifiedDate = SYSUTCDATETIME()
WHERE Id = @id AND IsDeleted = 0";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@name", ToStr(body, "Name"));
            cmd.Parameters.AddWithValue("@sub", NullIfEmpty(ToStr(body, "Subdomain")));
            cmd.Parameters.AddWithValue("@tz", string.IsNullOrWhiteSpace(ToStr(body, "TimeZone")) ? "SE Asia Standard Time" : ToStr(body, "TimeZone"));
            cmd.Parameters.AddWithValue("@remark", NullIfEmpty(ToStr(body, "Remark")));
            cmd.Parameters.AddWithValue("@status", ToInt(body, "Status") == 0 ? 1 : ToInt(body, "Status"));
            cmd.Parameters.AddWithValue("@user", user);
            cmd.ExecuteNonQuery();

            if (ToInt(body, "PlanId") > 0)
            {
                UpsertSubscription(conn, id, ToInt(body, "PlanId"), Math.Max(1, ToInt(body, "SeatCount")), user);
            }
        }

        return GetTenant(id)!;
    }

    public void SuspendTenant(int id, string user)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE dbo.Tenant SET Status = 2, ModifiedBy = @user, ModifiedDate = SYSUTCDATETIME() WHERE Id = @id AND IsDeleted = 0";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@user", user);
        cmd.ExecuteNonQuery();
        Audit(conn, id, "Suspend", user, "Tenant suspended");
    }

    public Dictionary<string, object?> AddHost(int tenantId, Dictionary<string, object?> body, string user)
    {
        var host = RequireHostName(body);
        using var conn = _sql.OpenCatalog();
        EnsureHostSchema(conn);
        if (GetTenant(tenantId) == null)
        {
            throw new InvalidOperationException("Tenant not found");
        }

        if (HostTaken(conn, host, 0))
        {
            throw new InvalidOperationException("This domain is already used");
        }

        var hosts = ListHosts(conn, tenantId);
        var local = TenantHostName.IsLocal(host);
        var makePrimary = hosts.Count == 0 || (local && ToBool(body, "IsPrimary"));
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
INSERT INTO dbo.TenantHost (TenantId, HostName, IsPrimary, CreatedDate)
OUTPUT INSERTED.Id
VALUES (@tid, @host, @primary, SYSUTCDATETIME())";
            cmd.Parameters.AddWithValue("@tid", tenantId);
            cmd.Parameters.AddWithValue("@host", host);
            cmd.Parameters.AddWithValue("@primary", makePrimary);
            var hostId = Convert.ToInt32(cmd.ExecuteScalar());
            InsertVerify(conn, hostId, local);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            throw new InvalidOperationException("This domain is already used");
        }

        if (makePrimary)
        {
            ClearOtherPrimary(conn, tenantId, host);
        }

        Audit(conn, tenantId, "AddHost", user, host);
        return GetTenant(tenantId)!;
    }

    public Dictionary<string, object?> SetPrimaryHost(int tenantId, int hostId, string user)
    {
        using var conn = _sql.OpenCatalog();
        EnsureHostSchema(conn);
        var host = RequireOwnedHost(conn, tenantId, hostId);
        if (!IsVerified(host))
        {
            throw new InvalidOperationException("Verify the domain before setting it as primary");
        }

        using (var clear = conn.CreateCommand())
        {
            clear.CommandText = "UPDATE dbo.TenantHost SET IsPrimary = 0 WHERE TenantId = @tid";
            clear.Parameters.AddWithValue("@tid", tenantId);
            clear.ExecuteNonQuery();
        }

        using (var set = conn.CreateCommand())
        {
            set.CommandText = "UPDATE dbo.TenantHost SET IsPrimary = 1 WHERE Id = @id AND TenantId = @tid";
            set.Parameters.AddWithValue("@id", hostId);
            set.Parameters.AddWithValue("@tid", tenantId);
            set.ExecuteNonQuery();
        }

        Audit(conn, tenantId, "SetPrimaryHost", user, Convert.ToString(host["HostName"]) ?? "");
        return GetTenant(tenantId)!;
    }

    public async Task<Dictionary<string, object?>> VerifyHostAsync(int tenantId, int hostId, string user)
    {
        using var conn = _sql.OpenCatalog();
        EnsureHostSchema(conn);
        var host = RequireOwnedHost(conn, tenantId, hostId);
        var name = Convert.ToString(host["HostName"]) ?? "";
        var token = Convert.ToString(host["VerifyToken"]) ?? "";
        var ok = TenantHostName.IsLocal(name) || await DnsHasTokenAsync(name, token);
        if (!ok)
        {
            throw new InvalidOperationException("Domain verification failed");
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
UPDATE dbo.TenantHostVerify
SET Status = 1, VerifiedDate = SYSUTCDATETIME()
WHERE TenantHostId = @id";
        cmd.Parameters.AddWithValue("@id", hostId);
        cmd.ExecuteNonQuery();
        Audit(conn, tenantId, "VerifyHost", user, name);
        return GetTenant(tenantId)!;
    }

    public Dictionary<string, object?> RemoveHost(int tenantId, int hostId, string user)
    {
        using var conn = _sql.OpenCatalog();
        EnsureHostSchema(conn);
        var host = RequireOwnedHost(conn, tenantId, hostId);
        var hosts = ListHosts(conn, tenantId);
        if (hosts.Count <= 1)
        {
            throw new InvalidOperationException("Keep at least one domain");
        }

        if (IsPrimary(host))
        {
            throw new InvalidOperationException("Change the primary domain first");
        }

        using (var delVerify = conn.CreateCommand())
        {
            delVerify.CommandText = "DELETE FROM dbo.TenantHostVerify WHERE TenantHostId = @id";
            delVerify.Parameters.AddWithValue("@id", hostId);
            delVerify.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand())
        {
            del.CommandText = "DELETE FROM dbo.TenantHost WHERE Id = @id AND TenantId = @tid";
            del.Parameters.AddWithValue("@id", hostId);
            del.Parameters.AddWithValue("@tid", tenantId);
            del.ExecuteNonQuery();
        }

        Audit(conn, tenantId, "RemoveHost", user, Convert.ToString(host["HostName"]) ?? "");
        return GetTenant(tenantId)!;
    }

    public void SetTenantModules(int tenantId, List<Dictionary<string, object?>> modules, string user)
    {
        using var conn = _sql.OpenCatalog();
        foreach (var module in modules)
        {
            var moduleId = ToInt(module, "Id");
            if (moduleId <= 0)
            {
                moduleId = ToInt(module, "ModuleId");
            }
            var enabled = ToBool(module, "IsEnabled");
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
MERGE dbo.TenantModule AS t
USING (SELECT @tid AS TenantId, @mid AS ModuleId) AS s
ON t.TenantId = s.TenantId AND t.ModuleId = s.ModuleId
WHEN MATCHED THEN UPDATE SET IsEnabled = @en, ModifiedDate = SYSUTCDATETIME()
WHEN NOT MATCHED THEN INSERT (TenantId, ModuleId, Source, IsEnabled) VALUES (@tid, @mid, 2, @en);";
            cmd.Parameters.AddWithValue("@tid", tenantId);
            cmd.Parameters.AddWithValue("@mid", moduleId);
            cmd.Parameters.AddWithValue("@en", enabled);
            cmd.ExecuteNonQuery();
        }

        SyncLicensedModules(tenantId);
        Audit(conn, tenantId, "Modules", user, "Tenant modules updated");
    }

    public List<Dictionary<string, object?>> ListPlans()
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT Id, Code, Name, BillingCycle, Price, Currency, MaxUsers, TrialDays, IsPublic, IsActive, Remark, CreatedDate, ModifiedDate
FROM dbo.SubscriptionPlan
ORDER BY Id";
        return ReadRows(cmd);
    }

    public Dictionary<string, object?>? GetPlan(int id)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT Id, Code, Name, BillingCycle, Price, Currency, MaxUsers, TrialDays, IsPublic, IsActive, Remark, CreatedDate, ModifiedDate
FROM dbo.SubscriptionPlan WHERE Id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        var rows = ReadRows(cmd);
        if (rows.Count == 0)
        {
            return null;
        }

        var item = rows[0];
        item["Modules"] = Query(conn, @"
SELECT m.Id, m.Code, m.Name, CAST(CASE WHEN pm.ModuleId IS NULL THEN 0 ELSE 1 END AS bit) AS IsEnabled
FROM dbo.Module m
LEFT JOIN dbo.PlanModule pm ON pm.ModuleId = m.Id AND pm.PlanId = @id
WHERE m.IsActive = 1
ORDER BY m.Sort, m.Id", id);
        item["Limits"] = Query(conn, "SELECT PlanId, LimitKey, LimitValue FROM dbo.PlanLimit WHERE PlanId = @id", id);
        return item;
    }

    public Dictionary<string, object?> SavePlan(Dictionary<string, object?> body)
    {
        var id = ToInt(body, "Id");
        using var conn = _sql.OpenCatalog();
        if (id <= 0)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
INSERT INTO dbo.SubscriptionPlan (Code, Name, BillingCycle, Price, Currency, MaxUsers, TrialDays, IsPublic, IsActive, Remark)
OUTPUT INSERTED.Id
VALUES (@code, @name, @cycle, @price, @cur, @max, @trial, @pub, @active, @remark)";
            BindPlan(cmd, body);
            id = Convert.ToInt32(cmd.ExecuteScalar());
        }
        else
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
UPDATE dbo.SubscriptionPlan
SET Code = @code, Name = @name, BillingCycle = @cycle, Price = @price, Currency = @cur,
    MaxUsers = @max, TrialDays = @trial, IsPublic = @pub, IsActive = @active, Remark = @remark,
    ModifiedDate = SYSUTCDATETIME()
WHERE Id = @id";
            cmd.Parameters.AddWithValue("@id", id);
            BindPlan(cmd, body);
            cmd.ExecuteNonQuery();
        }

        return GetPlan(id)!;
    }

    public void SavePlanModules(int planId, List<int> moduleIds)
    {
        using var conn = _sql.OpenCatalog();
        using (var del = conn.CreateCommand())
        {
            del.CommandText = "DELETE FROM dbo.PlanModule WHERE PlanId = @id";
            del.Parameters.AddWithValue("@id", planId);
            del.ExecuteNonQuery();
        }

        foreach (var moduleId in moduleIds.Distinct())
        {
            using var ins = conn.CreateCommand();
            ins.CommandText = "INSERT INTO dbo.PlanModule (PlanId, ModuleId) VALUES (@p, @m)";
            ins.Parameters.AddWithValue("@p", planId);
            ins.Parameters.AddWithValue("@m", moduleId);
            ins.ExecuteNonQuery();
        }
    }

    public void SavePlanLimits(int planId, List<Dictionary<string, object?>> limits)
    {
        using var conn = _sql.OpenCatalog();
        foreach (var limit in limits)
        {
            var key = ToStr(limit, "LimitKey");
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            object value = DBNull.Value;
            if (limit.TryGetValue("LimitValue", out var raw) && raw != null && raw.ToString() != "")
            {
                value = Convert.ToInt64(raw);
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
MERGE dbo.PlanLimit AS t
USING (SELECT @p AS PlanId, @k AS LimitKey) AS s
ON t.PlanId = s.PlanId AND t.LimitKey = s.LimitKey
WHEN MATCHED THEN UPDATE SET LimitValue = @v
WHEN NOT MATCHED THEN INSERT (PlanId, LimitKey, LimitValue) VALUES (@p, @k, @v);";
            cmd.Parameters.AddWithValue("@p", planId);
            cmd.Parameters.AddWithValue("@k", key);
            cmd.Parameters.AddWithValue("@v", value);
            cmd.ExecuteNonQuery();
        }
    }

    public List<Dictionary<string, object?>> ListModules()
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Code, Name, Sort, IsCore, IsActive, Remark FROM dbo.Module WHERE IsActive = 1 ORDER BY Sort, Id";
        return ReadRows(cmd);
    }

    public List<Dictionary<string, object?>> ListClientKeys(int tenantId)
    {
        using var conn = _sql.OpenCatalog();
        return Query(conn, @"
SELECT Id, TenantId, KeyPrefix, Name, Status, ExpireDate, LastUsedDate, CreatedBy, CreatedDate, ModifiedDate
FROM dbo.TenantClientKey
WHERE TenantId = @id AND IsDeleted = 0
ORDER BY Id DESC", tenantId);
    }

    public Dictionary<string, object?> IssueClientKey(int tenantId, string name, string user)
    {
        var key = ClientKeyHasher.NewClientKey();
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO dbo.TenantClientKey (TenantId, KeyPrefix, KeyHash, Name, Status, CreatedBy, ModifiedBy)
OUTPUT INSERTED.Id
VALUES (@tid, @prefix, @hash, @name, 1, @user, @user)";
        cmd.Parameters.AddWithValue("@tid", tenantId);
        cmd.Parameters.AddWithValue("@prefix", ClientKeyHasher.Prefix(key));
        cmd.Parameters.AddWithValue("@hash", ClientKeyHasher.Hash(key));
        cmd.Parameters.AddWithValue("@name", string.IsNullOrWhiteSpace(name) ? "Client key" : name);
        cmd.Parameters.AddWithValue("@user", user);
        var id = Convert.ToInt32(cmd.ExecuteScalar());
        Audit(conn, tenantId, "IssueClientKey", user, "Client key issued");
        return new Dictionary<string, object?>
        {
            ["Id"] = id,
            ["TenantId"] = tenantId,
            ["KeyPrefix"] = ClientKeyHasher.Prefix(key),
            ["ClientKey"] = key,
            ["Name"] = name,
            ["Status"] = 1
        };
    }

    public void RevokeClientKey(int tenantId, int keyId, string user, IRefreshTokenStore refresh)
    {
        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
UPDATE dbo.TenantClientKey
SET Status = 0, ModifiedBy = @user, ModifiedDate = SYSUTCDATETIME()
WHERE Id = @id AND TenantId = @tid AND IsDeleted = 0";
        cmd.Parameters.AddWithValue("@id", keyId);
        cmd.Parameters.AddWithValue("@tid", tenantId);
        cmd.Parameters.AddWithValue("@user", user);
        cmd.ExecuteNonQuery();
        refresh.RevokeAllForKey(keyId);
        Audit(conn, tenantId, "RevokeClientKey", user, "Client key revoked");
    }

    public Dictionary<string, object?> RotateClientKey(int tenantId, int keyId, string user, IRefreshTokenStore refresh)
    {
        RevokeClientKey(tenantId, keyId, user, refresh);
        return IssueClientKey(tenantId, "Rotated key", user);
    }

    private void ProvisionTenant(SqlConnection conn, int tenantId, string code, int planId, int seatCount, string user)
    {
        var dbName = "ART_ERP_" + new string(code.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(dbName) || dbName == "ART_ERP_")
        {
            dbName = "ART_ERP_T" + tenantId;
        }

        using (var master = _sql.OpenMaster())
        using (var create = master.CreateCommand())
        {
            create.CommandText = $"IF DB_ID(@name) IS NULL CREATE DATABASE [{dbName.Replace("]", "]]")}]";
            create.Parameters.AddWithValue("@name", dbName);
            // CREATE DATABASE cannot use parameter for name; dbName is sanitized.
            create.Parameters.Clear();
            create.CommandText = $"IF DB_ID(N'{dbName.Replace("'", "''")}') IS NULL CREATE DATABASE [{dbName.Replace("]", "]]")}]";
            create.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
INSERT INTO dbo.TenantDatabase (TenantId, ServerName, DatabaseName, AuthMode, Status)
VALUES (@tid, @server, @db, 1, 1)";
            cmd.Parameters.AddWithValue("@tid", tenantId);
            cmd.Parameters.AddWithValue("@server", _sql.TenantServer);
            cmd.Parameters.AddWithValue("@db", dbName);
            cmd.ExecuteNonQuery();
        }

        if (planId <= 0)
        {
            planId = 4;
        }

        UpsertSubscription(conn, tenantId, planId, Math.Max(1, seatCount), user);
        CopyPlanModules(conn, tenantId, planId);
        EnsureTenantLicenseTables(dbName);
        SyncLicensedModules(tenantId);
        EnsureHostSchema(conn);
        EnsureDefaultHost(conn, tenantId);
        Audit(conn, tenantId, "Provision", user, "Tenant provisioned");
    }

    private void EnsureTenantLicenseTables(string dbName)
    {
        using var conn = _sql.OpenDatabase(dbName);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
IF OBJECT_ID(N'dbo.LicenseSnapshot', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LicenseSnapshot (
        Id INT NOT NULL CONSTRAINT PK_LicenseSnapshot PRIMARY KEY,
        TenantCode NVARCHAR(64) NOT NULL,
        PlanCode NVARCHAR(64) NULL,
        SubscriptionStatus TINYINT NULL,
        SeatCount INT NULL,
        ActiveUserCount INT NULL,
        StartDate DATETIME2(0) NULL,
        EndDate DATETIME2(0) NULL,
        SyncedDate DATETIME2(0) NOT NULL CONSTRAINT DF_LicenseSnapshot_SyncedDate DEFAULT (SYSUTCDATETIME())
    );
END
IF OBJECT_ID(N'dbo.LicensedModule', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LicensedModule (
        ModuleCode NVARCHAR(64) NOT NULL CONSTRAINT PK_LicensedModule PRIMARY KEY,
        ModuleName NVARCHAR(128) NOT NULL,
        IsEnabled BIT NOT NULL CONSTRAINT DF_LicensedModule_IsEnabled DEFAULT (1),
        ExpireDate DATETIME2(0) NULL,
        SyncedDate DATETIME2(0) NOT NULL CONSTRAINT DF_LicensedModule_SyncedDate DEFAULT (SYSUTCDATETIME())
    );
END";
        cmd.ExecuteNonQuery();
    }

    private void SyncLicensedModules(int tenantId)
    {
        string? dbName;
        string tenantCode;
        using (var conn = _sql.OpenCatalog())
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT t.Code, d.DatabaseName
FROM dbo.Tenant t
LEFT JOIN dbo.TenantDatabase d ON d.TenantId = t.Id AND d.Status = 1
WHERE t.Id = @id";
            cmd.Parameters.AddWithValue("@id", tenantId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
            {
                return;
            }
            tenantCode = reader.GetString(0);
            dbName = reader.IsDBNull(1) ? null : reader.GetString(1);
        }

        if (string.IsNullOrWhiteSpace(dbName))
        {
            return;
        }

        EnsureTenantLicenseTables(dbName);
        using var catalog = _sql.OpenCatalog();
        using var modules = catalog.CreateCommand();
        modules.CommandText = @"
SELECT m.Code, m.Name, CAST(ISNULL(tm.IsEnabled, 0) AS bit) AS IsEnabled, tm.ExpireDate
FROM dbo.Module m
LEFT JOIN dbo.TenantModule tm ON tm.ModuleId = m.Id AND tm.TenantId = @id
WHERE m.IsActive = 1";
        modules.Parameters.AddWithValue("@id", tenantId);
        var rows = ReadRows(modules);

        using var tenantDb = _sql.OpenDatabase(dbName);
        using (var del = tenantDb.CreateCommand())
        {
            del.CommandText = "DELETE FROM dbo.LicensedModule";
            del.ExecuteNonQuery();
        }

        foreach (var row in rows)
        {
            if (!Equals(row["IsEnabled"], true) && !Equals(row["IsEnabled"], (byte)1))
            {
                continue;
            }

            using var ins = tenantDb.CreateCommand();
            ins.CommandText = "INSERT INTO dbo.LicensedModule (ModuleCode, ModuleName, IsEnabled, ExpireDate) VALUES (@c, @n, 1, @e)";
            ins.Parameters.AddWithValue("@c", row["Code"] ?? "");
            ins.Parameters.AddWithValue("@n", row["Name"] ?? "");
            ins.Parameters.AddWithValue("@e", row["ExpireDate"] ?? DBNull.Value);
            ins.ExecuteNonQuery();
        }

        using var snap = tenantDb.CreateCommand();
        snap.CommandText = @"
MERGE dbo.LicenseSnapshot AS t
USING (SELECT 1 AS Id) AS s ON t.Id = s.Id
WHEN MATCHED THEN UPDATE SET TenantCode = @code, SyncedDate = SYSUTCDATETIME()
WHEN NOT MATCHED THEN INSERT (Id, TenantCode) VALUES (1, @code);";
        snap.Parameters.AddWithValue("@code", tenantCode);
        snap.ExecuteNonQuery();
    }

    private static void CopyPlanModules(SqlConnection conn, int tenantId, int planId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO dbo.TenantModule (TenantId, ModuleId, Source, IsEnabled)
SELECT @tid, pm.ModuleId, 1, 1
FROM dbo.PlanModule pm
WHERE pm.PlanId = @pid
  AND NOT EXISTS (SELECT 1 FROM dbo.TenantModule tm WHERE tm.TenantId = @tid AND tm.ModuleId = pm.ModuleId)";
        cmd.Parameters.AddWithValue("@tid", tenantId);
        cmd.Parameters.AddWithValue("@pid", planId);
        cmd.ExecuteNonQuery();
    }

    private static void UpsertSubscription(SqlConnection conn, int tenantId, int planId, int seats, string user)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
IF EXISTS (SELECT 1 FROM dbo.TenantSubscription WHERE TenantId = @tid AND IsDeleted = 0 AND Status IN (1,2,3))
    UPDATE dbo.TenantSubscription
    SET PlanId = @pid, SeatCount = @seats, ModifiedBy = @user, ModifiedDate = SYSUTCDATETIME()
    WHERE TenantId = @tid AND IsDeleted = 0 AND Status IN (1,2,3)
ELSE
    INSERT INTO dbo.TenantSubscription (TenantId, PlanId, Status, SeatCount, StartDate, AutoRenew, CreatedBy, ModifiedBy)
    VALUES (@tid, @pid, 2, @seats, SYSUTCDATETIME(), 1, @user, @user)";
        cmd.Parameters.AddWithValue("@tid", tenantId);
        cmd.Parameters.AddWithValue("@pid", planId);
        cmd.Parameters.AddWithValue("@seats", seats);
        cmd.Parameters.AddWithValue("@user", user);
        cmd.ExecuteNonQuery();
    }

    private static void Audit(SqlConnection conn, int tenantId, string action, string user, string remark)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO dbo.SubscriptionAuditLog (TenantId, Action, ChangedBy, Remark)
VALUES (@tid, @action, @user, @remark)";
        cmd.Parameters.AddWithValue("@tid", tenantId);
        cmd.Parameters.AddWithValue("@action", action);
        cmd.Parameters.AddWithValue("@user", user);
        cmd.Parameters.AddWithValue("@remark", remark);
        cmd.ExecuteNonQuery();
    }

    private static void BindPlan(SqlCommand cmd, Dictionary<string, object?> body)
    {
        cmd.Parameters.AddWithValue("@code", ToStr(body, "Code"));
        cmd.Parameters.AddWithValue("@name", ToStr(body, "Name"));
        cmd.Parameters.AddWithValue("@cycle", ToInt(body, "BillingCycle") == 0 ? 1 : ToInt(body, "BillingCycle"));
        cmd.Parameters.AddWithValue("@price", ToDec(body, "Price"));
        cmd.Parameters.AddWithValue("@cur", string.IsNullOrWhiteSpace(ToStr(body, "Currency")) ? "VND" : ToStr(body, "Currency"));
        cmd.Parameters.AddWithValue("@max", body.ContainsKey("MaxUsers") && body["MaxUsers"] != null && body["MaxUsers"]!.ToString() != "" ? ToInt(body, "MaxUsers") : DBNull.Value);
        cmd.Parameters.AddWithValue("@trial", ToInt(body, "TrialDays"));
        cmd.Parameters.AddWithValue("@pub", ToBool(body, "IsPublic"));
        cmd.Parameters.AddWithValue("@active", !body.ContainsKey("IsActive") || ToBool(body, "IsActive"));
        cmd.Parameters.AddWithValue("@remark", NullIfEmpty(ToStr(body, "Remark")));
    }

    private static void EnsureHostSchema(SqlConnection conn)
    {
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
IF OBJECT_ID(N'dbo.TenantHostVerify', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantHostVerify (
        TenantHostId INT NOT NULL CONSTRAINT PK_TenantHostVerify PRIMARY KEY,
        VerifyToken NVARCHAR(64) NOT NULL,
        Status TINYINT NOT NULL CONSTRAINT DF_TenantHostVerify_Status DEFAULT (0),
        VerifiedDate DATETIME2(0) NULL,
        CONSTRAINT FK_TenantHostVerify_Host FOREIGN KEY (TenantHostId) REFERENCES dbo.TenantHost(Id)
    );
END";
            cmd.ExecuteNonQuery();
        }

        using var backfill = conn.CreateCommand();
        backfill.CommandText = @"
INSERT INTO dbo.TenantHostVerify (TenantHostId, VerifyToken, Status, VerifiedDate)
SELECT h.Id, REPLACE(CONVERT(varchar(36), NEWID()), '-', ''), 1, SYSUTCDATETIME()
FROM dbo.TenantHost h
WHERE NOT EXISTS (SELECT 1 FROM dbo.TenantHostVerify v WHERE v.TenantHostId = h.Id)";
        backfill.ExecuteNonQuery();
    }

    private static List<Dictionary<string, object?>> ListHosts(SqlConnection conn, int tenantId)
    {
        return Query(conn, @"
SELECT h.Id, h.TenantId, h.HostName, h.IsPrimary,
       CAST(ISNULL(v.Status, 1) AS tinyint) AS Status,
       v.VerifyToken, v.VerifiedDate
FROM dbo.TenantHost h
LEFT JOIN dbo.TenantHostVerify v ON v.TenantHostId = h.Id
WHERE h.TenantId = @id
ORDER BY h.IsPrimary DESC, h.Id", tenantId);
    }

    private static string RequireHostName(Dictionary<string, object?> body)
    {
        var host = TenantHostName.Normalize(ToStr(body, "HostName"));
        if (!TenantHostName.IsValid(host))
        {
            throw new InvalidOperationException("Invalid domain");
        }
        return host;
    }

    private static bool HostTaken(SqlConnection conn, string host, int exceptId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM dbo.TenantHost WHERE HostName = @host AND Id <> @id";
        cmd.Parameters.AddWithValue("@host", host);
        cmd.Parameters.AddWithValue("@id", exceptId);
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    private static void InsertVerify(SqlConnection conn, int hostId, bool verified)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO dbo.TenantHostVerify (TenantHostId, VerifyToken, Status, VerifiedDate)
VALUES (@id, @token, @status, @verified)";
        cmd.Parameters.AddWithValue("@id", hostId);
        cmd.Parameters.AddWithValue("@token", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("@status", verified ? 1 : 0);
        cmd.Parameters.AddWithValue("@verified", verified ? DateTime.UtcNow : DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static void ClearOtherPrimary(SqlConnection conn, int tenantId, string host)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE dbo.TenantHost SET IsPrimary = CASE WHEN HostName = @host THEN 1 ELSE 0 END WHERE TenantId = @tid";
        cmd.Parameters.AddWithValue("@host", host);
        cmd.Parameters.AddWithValue("@tid", tenantId);
        cmd.ExecuteNonQuery();
    }

    private static Dictionary<string, object?> RequireOwnedHost(SqlConnection conn, int tenantId, int hostId)
    {
        var row = ListHosts(conn, tenantId).FirstOrDefault(h => Convert.ToInt32(h["Id"]) == hostId);
        if (row == null)
        {
            throw new InvalidOperationException("Domain not found");
        }
        return row;
    }

    private static bool IsVerified(Dictionary<string, object?> host) =>
        Convert.ToInt32(host["Status"] ?? 0) == 1;

    private static bool IsPrimary(Dictionary<string, object?> host) =>
        Equals(host["IsPrimary"], true) || Equals(host["IsPrimary"], (byte)1) || Convert.ToInt32(host["IsPrimary"] ?? 0) == 1;

    private static async Task<bool> DnsHasTokenAsync(string host, string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var expected = "art-erp-verify=" + token;
        foreach (var url in new[]
        {
            "https://dns.google/resolve?name=" + Uri.EscapeDataString(host) + "&type=TXT",
            "https://cloudflare-dns.com/dns-query?name=" + Uri.EscapeDataString(host) + "&type=TXT"
        })
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("Accept", "application/dns-json");
                using var res = await DnsHttp.SendAsync(req);
                if (!res.IsSuccessStatusCode)
                {
                    continue;
                }

                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                if (!doc.RootElement.TryGetProperty("Answer", out var answers) || answers.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var answer in answers.EnumerateArray())
                {
                    var data = answer.TryGetProperty("data", out var d) ? d.GetString() ?? "" : "";
                    data = data.Replace("\"", "").Trim();
                    if (data.Contains(expected, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Try the next resolver.
            }
        }

        return false;
    }

    private static void EnsureDefaultHost(SqlConnection conn, int tenantId)
    {
        if (ListHosts(conn, tenantId).Count > 0)
        {
            return;
        }

        using var read = conn.CreateCommand();
        read.CommandText = "SELECT Subdomain FROM dbo.Tenant WHERE Id = @id";
        read.Parameters.AddWithValue("@id", tenantId);
        var subdomain = TenantHostName.Normalize(Convert.ToString(read.ExecuteScalar()));
        if (string.IsNullOrWhiteSpace(subdomain))
        {
            return;
        }

        var host = TenantHostName.IsValid(subdomain) ? subdomain : TenantHostName.Normalize(subdomain + ".localhost");
        if (!TenantHostName.IsValid(host) || HostTaken(conn, host, 0))
        {
            return;
        }

        using var ins = conn.CreateCommand();
        ins.CommandText = @"
INSERT INTO dbo.TenantHost (TenantId, HostName, IsPrimary, CreatedDate)
OUTPUT INSERTED.Id
VALUES (@tid, @host, 1, SYSUTCDATETIME())";
        ins.Parameters.AddWithValue("@tid", tenantId);
        ins.Parameters.AddWithValue("@host", host);
        var hostId = Convert.ToInt32(ins.ExecuteScalar());
        InsertVerify(conn, hostId, TenantHostName.IsLocal(host));
    }

    private static List<Dictionary<string, object?>> Query(SqlConnection conn, string sql, int id)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("@id", id);
        return ReadRows(cmd);
    }

    private static List<Dictionary<string, object?>> ReadRows(SqlCommand cmd)
    {
        var list = new List<Dictionary<string, object?>>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            list.Add(row);
        }
        return list;
    }

    private static object ParseByte(string? status)
    {
        if (string.IsNullOrWhiteSpace(status) || !byte.TryParse(status, out var value))
        {
            return DBNull.Value;
        }
        return value;
    }

    private static int ToInt(Dictionary<string, object?> body, string key)
    {
        if (!body.TryGetValue(key, out var value) || value == null || value is DBNull)
        {
            return 0;
        }
        if (value is System.Text.Json.JsonElement el)
        {
            if (el.ValueKind == System.Text.Json.JsonValueKind.Number && el.TryGetInt32(out var n))
            {
                return n;
            }
            if (el.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(el.GetString(), out n))
            {
                return n;
            }
            return 0;
        }
        return Convert.ToInt32(value);
    }

    private static decimal ToDec(Dictionary<string, object?> body, string key)
    {
        if (!body.TryGetValue(key, out var value) || value == null)
        {
            return 0;
        }
        if (value is System.Text.Json.JsonElement el)
        {
            if (el.ValueKind == System.Text.Json.JsonValueKind.Number && el.TryGetDecimal(out var n))
            {
                return n;
            }
            if (el.ValueKind == System.Text.Json.JsonValueKind.String && decimal.TryParse(el.GetString(), out n))
            {
                return n;
            }
            return 0;
        }
        return Convert.ToDecimal(value);
    }

    private static bool ToBool(Dictionary<string, object?> body, string key)
    {
        if (!body.TryGetValue(key, out var value) || value == null)
        {
            return false;
        }
        if (value is bool b)
        {
            return b;
        }
        if (value is System.Text.Json.JsonElement el)
        {
            return el.ValueKind == System.Text.Json.JsonValueKind.True || (el.ValueKind == System.Text.Json.JsonValueKind.String && bool.TryParse(el.GetString(), out var p) && p);
        }
        return Convert.ToBoolean(value);
    }

    private static string ToStr(Dictionary<string, object?> body, string key)
    {
        if (!body.TryGetValue(key, out var value) || value == null)
        {
            return string.Empty;
        }
        if (value is System.Text.Json.JsonElement el)
        {
            return el.ValueKind == System.Text.Json.JsonValueKind.String ? el.GetString() ?? "" : el.ToString();
        }
        return Convert.ToString(value) ?? string.Empty;
    }

    public int? FindTenantByHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        host = TenantHostName.Normalize(host);
        if (!TenantHostName.IsValid(host) || TenantHostName.IsLocal(host))
        {
            return null;
        }

        using var conn = _sql.OpenCatalog();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT TOP 1 t.Id
FROM dbo.TenantHost h
INNER JOIN dbo.Tenant t ON t.Id = h.TenantId AND t.IsDeleted = 0
WHERE h.HostName = @host AND t.Status = 1
ORDER BY h.IsPrimary DESC, h.Id";
        cmd.Parameters.AddWithValue("@host", host);
        var result = cmd.ExecuteScalar();
        return result != null ? Convert.ToInt32(result) : null;
    }

    private static object NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? DBNull.Value : value;
}
