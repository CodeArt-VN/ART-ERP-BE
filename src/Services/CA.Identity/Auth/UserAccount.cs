namespace CA.Identity.Auth;

public sealed class UserAccount
{
    public string Id { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public string? PasswordHash { get; set; }
}

public interface IUserAccountStore
{
    Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default);
}
