using CA.DAL;
using CA.OSM.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CA.OSM.Tests;

/// <summary>Runs only when CA_OSM_TEST_CONNECTION points at a SQL Server where a scratch database can be created.</summary>
public sealed class SqlFactAttribute : FactAttribute
{
    public SqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(OsmDatabase.EnvVar)))
            Skip = $"Set {OsmDatabase.EnvVar} to run SQL integration tests.";
    }
}

public sealed class OsmDatabase : IAsyncLifetime
{
    public const string EnvVar = "CA_OSM_TEST_CONNECTION";
    public const string Tenant = "1";

    private string? _master;
    private readonly string _name = "CA_OSM_TEST_" + Guid.NewGuid().ToString("N")[..8];

    public ServiceProvider Services { get; private set; } = null!;
    public int CategoryId { get; private set; }

    public async Task InitializeAsync()
    {
        var cs = Environment.GetEnvironmentVariable(EnvVar);
        if (string.IsNullOrWhiteSpace(cs)) return;

        _master = new SqlConnectionStringBuilder(cs) { InitialCatalog = "master" }.ConnectionString;
        await Exec(_master, $"CREATE DATABASE [{_name}]");
        var db = new SqlConnectionStringBuilder(cs) { InitialCatalog = _name }.ConnectionString;
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "sql"), "*.sql").Order())
            await Exec(db, await File.ReadAllTextAsync(file));

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = db,
            ["Tenant:DefaultId"] = Tenant,
            ["Osm:Workers:Enabled"] = "false"
        }).Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddCaDal();
        services.AddOsm(config);
        Services = services.BuildServiceProvider();

        await using var scope = Open();
        CategoryId = await scope.Db.ExecuteScalarAsync<int>(
            "INSERT INTO dbo.tbl_OSM_Category (Code, Name) OUTPUT INSERTED.Id VALUES (N'ORDER', N'Order')");
        await scope.Db.ExecuteAsync("UPDATE dbo.tbl_OSM_Channel SET RateLimitPerSec = 1000000");
    }

    public DbScope Open() => Services.GetRequiredService<UseDb>().Open(Tenant);

    public Task PumpAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_master is null) return;
        if (Services is not null) await Services.DisposeAsync();
        SqlConnection.ClearAllPools();
        await Exec(_master, $"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]");
    }

    private static async Task Exec(string cs, string sql)
    {
        await using var c = new SqlConnection(cs);
        await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c) { CommandTimeout = 120 };
        await cmd.ExecuteNonQueryAsync();
    }
}
