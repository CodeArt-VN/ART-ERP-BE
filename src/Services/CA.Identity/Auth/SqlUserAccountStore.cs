using ART.ERP.DAL;

namespace CA.Identity.Auth;

/// <summary>
/// Reads login rows from <c>AspNetUsers</c> through DAL.
/// </summary>
public sealed class SqlUserAccountStore : IUserAccountStore
{
    private readonly IDataAccess _dataAccess;

    public SqlUserAccountStore(IDataAccess dataAccess)
    {
        _dataAccess = dataAccess;
    }

    public Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT TOP (1) Id, UserName, PasswordHash
            FROM dbo.AspNetUsers
            WHERE UserName = @UserName
            """;
        return _dataAccess.QueryFirstOrDefaultAsync<UserAccount>(sql, new { UserName = userName }, cancellationToken);
    }
}
