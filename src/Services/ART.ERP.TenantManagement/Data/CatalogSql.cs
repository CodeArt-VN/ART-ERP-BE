using Microsoft.Data.SqlClient;

namespace ART.ERP.TenantManagement.Data;

public sealed class CatalogSql
{
    private readonly string _catalog;
    private readonly IConfiguration _configuration;

    public CatalogSql(IConfiguration configuration)
    {
        _configuration = configuration;
        _catalog = configuration.GetConnectionString("Catalog")
            ?? throw new InvalidOperationException("ConnectionStrings:Catalog is not configured.");
    }

    public SqlConnection OpenCatalog()
    {
        var conn = new SqlConnection(_catalog);
        conn.Open();
        return conn;
    }

    public SqlConnection OpenMaster()
    {
        var builder = new SqlConnectionStringBuilder(_catalog)
        {
            InitialCatalog = "master"
        };
        var conn = new SqlConnection(builder.ConnectionString);
        conn.Open();
        return conn;
    }

    public SqlConnection OpenDatabase(string databaseName)
    {
        var builder = new SqlConnectionStringBuilder(_catalog)
        {
            InitialCatalog = databaseName
        };
        var conn = new SqlConnection(builder.ConnectionString);
        conn.Open();
        return conn;
    }

    public string TenantServer => _configuration["TenantSql:Server"] ?? new SqlConnectionStringBuilder(_catalog).DataSource;
}
