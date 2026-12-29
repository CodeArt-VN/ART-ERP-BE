using CA.DAL;

namespace CA.Identity.Infrastructure;

/// <summary>
/// Reads login rows from <c>AspNetUsers</c> through DAL.
/// Each tenant has its own database, so the connection resolved by DAL scopes the rows.
/// </summary>
public sealed class SqlUserAccountStore : IUserAccountStore
{
    private readonly IDataAccess _dataAccess;

    /// <summary>Creates the store.</summary>
    /// <param name="dataAccess">Tenant-scoped data access.</param>
    public SqlUserAccountStore(IDataAccess dataAccess)
    {
        _dataAccess = dataAccess;
    }

    /// <inheritdoc />
    public Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT TOP (1) Id, UserName, PasswordHash
            FROM dbo.AspNetUsers
            WHERE UserName = @UserName
            """;
        return _dataAccess.QueryFirstOrDefaultAsync<UserAccount>(sql, new { UserName = userName }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<UserAccount?> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT TOP (1) Id, UserName, PasswordHash
            FROM dbo.AspNetUsers
            WHERE Id = @Id
            """;
        return _dataAccess.QueryFirstOrDefaultAsync<UserAccount>(sql, new { Id = id }, cancellationToken);
    }
}
