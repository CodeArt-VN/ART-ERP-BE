using ART.ERP.TenantManagement.Auth;
using ART.ERP.TenantManagement.Data;

namespace ART.ERP.TenantManagement.Seed;

public sealed class DevClientKeySeeder : IHostedService
{
    private readonly IHostEnvironment _env;
    private readonly CatalogSql _sql;
    private readonly ILogger<DevClientKeySeeder> _logger;

    public DevClientKeySeeder(IHostEnvironment env, CatalogSql sql, ILogger<DevClientKeySeeder> logger)
    {
        _env = env;
        _sql = sql;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_env.IsDevelopment())
        {
            return Task.CompletedTask;
        }

        using var conn = _sql.OpenCatalog();
        using var countCmd = conn.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(*) FROM dbo.TenantClientKey WHERE TenantId = 1 AND IsDeleted = 0 AND Status = 1";
        var count = Convert.ToInt32(countCmd.ExecuteScalar());
        if (count > 0)
        {
            return Task.CompletedTask;
        }

        var key = ClientKeyHasher.NewClientKey();
        using var insert = conn.CreateCommand();
        insert.CommandText = @"
INSERT INTO dbo.TenantClientKey (TenantId, KeyPrefix, KeyHash, Name, Status, CreatedBy, ModifiedBy)
VALUES (1, @prefix, @hash, N'DEFAULT local', 1, N'seed', N'seed')";
        insert.Parameters.AddWithValue("@prefix", ClientKeyHasher.Prefix(key));
        insert.Parameters.AddWithValue("@hash", ClientKeyHasher.Hash(key));
        insert.ExecuteNonQuery();

        var dir = Path.Combine(_env.ContentRootPath, "..", "..", "..", ".local");
        Directory.CreateDirectory(dir);
        var path = Path.GetFullPath(Path.Combine(dir, "tenant-management-client-key.txt"));
        File.WriteAllText(path, key);
        _logger.LogInformation("Seeded DEFAULT client key file at {Path}", path);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
