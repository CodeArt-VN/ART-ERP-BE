namespace CA.OSM.Features.Subscription;

/// <summary>Device registration of the signed-in user.</summary>
/// <param name="Platform">IOS, ANDROID or WEB.</param>
/// <param name="Token">Push token.</param>
/// <param name="IsActive">False revokes the token, for example on sign-out.</param>
public sealed record UpsertDeviceRequest(string Platform, string Token, bool IsActive = true);

/// <summary>Registered device.</summary>
/// <param name="Id">Device id.</param>
/// <param name="Platform">Platform.</param>
/// <param name="IsActive">Whether the token is active.</param>
public sealed record DeviceResponse(long Id, string Platform, bool IsActive);

/// <summary>One preference to change.</summary>
/// <param name="IDCategory">Category id.</param>
/// <param name="ChannelCode">Channel code.</param>
/// <param name="IsEnabled">Whether the user receives this combination.</param>
public sealed record PreferenceItem(int IDCategory, string ChannelCode, bool IsEnabled);

/// <summary>Preference changes of the signed-in user.</summary>
/// <param name="Items">Preferences to set.</param>
/// <param name="PreferredLang">Optional preferred language.</param>
public sealed record SetPreferencesRequest(IReadOnlyList<PreferenceItem>? Items, string? PreferredLang = null);

/// <summary>Stored preference.</summary>
public sealed class PreferenceResponse
{
    /// <summary>Category id.</summary>
    public int IDCategory { get; set; }

    /// <summary>Category code.</summary>
    public string CategoryCode { get; set; } = string.Empty;

    /// <summary>Channel code.</summary>
    public string ChannelCode { get; set; } = string.Empty;

    /// <summary>Whether delivery is enabled.</summary>
    public bool IsEnabled { get; set; }
}

/// <summary>Preferences of the signed-in user. Combinations not listed are enabled.</summary>
/// <param name="PreferredLang">Preferred language.</param>
/// <param name="Items">Stored preferences.</param>
public sealed record PreferencesResponse(string PreferredLang, IReadOnlyList<PreferenceResponse> Items);

/// <summary>Contact snapshot of one user.</summary>
/// <param name="IDUser">User id from CA.Identity.</param>
/// <param name="Email">Email address.</param>
/// <param name="Phone">Phone number.</param>
/// <param name="PreferredLang">Preferred language.</param>
/// <param name="IsDisabled">Whether the user receives nothing.</param>
public sealed record UserSnapshot(string IDUser, string? Email = null, string? Phone = null, string? PreferredLang = null, bool IsDisabled = false);

/// <summary>Bulk user snapshot update from another service.</summary>
/// <param name="Users">Snapshots to upsert.</param>
public sealed record SyncUsersRequest(IReadOnlyList<UserSnapshot> Users);

/// <summary>Result of a bulk update.</summary>
/// <param name="Affected">Rows written.</param>
public sealed record AffectedResponse(int Affected);

/// <summary>One subscriber returned to the execution plane.</summary>
public sealed class SubscriberDispatchRow
{
    /// <summary>Subscriber id used as the range cursor.</summary>
    public long Id { get; set; }

    /// <summary>User key.</summary>
    public string UserKey { get; set; } = string.Empty;

    /// <summary>Email address.</summary>
    public string? Email { get; set; }

    /// <summary>Phone number.</summary>
    public string? Phone { get; set; }

    /// <summary>Preferred language.</summary>
    public string PreferredLang { get; set; } = "vi";

    /// <summary>False when the user opted out of the requested category and channel.</summary>
    public bool IsEnabled { get; set; } = true;
}

/// <summary>Paged subscriber response for the execution plane.</summary>
/// <param name="Items">Subscribers.</param>
/// <param name="Next">Cursor for the next page.</param>
/// <param name="HasMore">Whether more rows exist.</param>
public sealed record SubscriberDispatchPage(IReadOnlyList<SubscriberDispatchRow> Items, string? Next, bool HasMore);

/// <summary>One active device endpoint.</summary>
public sealed class DeviceDispatchRow
{
    /// <summary>Device id.</summary>
    public long Id { get; set; }

    /// <summary>Platform.</summary>
    public string Platform { get; set; } = string.Empty;

    /// <summary>Push token.</summary>
    public string Token { get; set; } = string.Empty;
}

/// <summary>Active devices of one user.</summary>
/// <param name="Items">Devices.</param>
public sealed record DeviceDispatchPage(IReadOnlyList<DeviceDispatchRow> Items);
