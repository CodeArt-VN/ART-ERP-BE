namespace ART.ERP.DAL;

/// <summary>
/// Ambient unit of work for the current <see cref="IDataAccess"/> scope.
/// </summary>
public interface IDalTransaction : IAsyncDisposable
{
    /// <summary>Commits the current transaction.</summary>
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>Rolls back the current transaction.</summary>
    Task RollbackAsync(CancellationToken cancellationToken = default);
}
