using CA.DAL;

namespace CA.OSM.Features.Subscription;

/// <summary>Business rules for user subscriptions.</summary>
public static partial class BS_Subscription
{
    /// <summary>Returns the subscriber id of a user, creating it when missing. Call inside a transaction.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Subscriber id.</returns>
    public static async Task<long> EnsureAsync(IDataAccess db, string userId, CancellationToken ct)
    {
        var id = await db.ExecuteScalarAsync<long?>(
            "SELECT Id FROM dbo.tbl_OSM_Subscriber WITH (UPDLOCK, HOLDLOCK) WHERE UserKey = @UserKey AND IsDeleted = 0",
            new { UserKey = userId }, ct);
        return id ?? await db.ExecuteScalarAsync<long>(
            "INSERT INTO dbo.tbl_OSM_Subscriber (UserKey) OUTPUT INSERTED.Id VALUES (@UserKey)",
            new { UserKey = userId }, ct);
    }

    /// <summary>Validates a language code.</summary>
    /// <param name="lang">Language.</param>
    /// <returns>True when valid.</returns>
    public static bool IsLang(string lang) => lang.Length is > 0 and <= 10 && lang.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
