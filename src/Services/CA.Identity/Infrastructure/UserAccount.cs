namespace CA.Identity.Infrastructure;

/// <summary>User account used for authentication.</summary>
public sealed class UserAccount
{
    /// <summary>User identifier.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Login name.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Stored password hash.</summary>
    public string? PasswordHash { get; set; }
}

/// <summary>Looks up user accounts in the current tenant database.</summary>
public interface IUserAccountStore
{
    /// <summary>Finds a user by login name.</summary>
    /// <param name="userName">Login name.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The user, or <see langword="null"/> when not found.</returns>
    Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default);

    /// <summary>Finds a user by identifier.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The user, or <see langword="null"/> when not found.</returns>
    Task<UserAccount?> FindByIdAsync(string id, CancellationToken cancellationToken = default);
}
