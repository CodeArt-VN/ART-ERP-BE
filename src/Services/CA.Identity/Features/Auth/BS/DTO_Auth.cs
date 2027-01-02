using System.Text.Json.Serialization;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.Auth;

/// <summary>Signed-in user profile with roles.</summary>
/// <param name="Id">User identifier.</param>
/// <param name="UserName">Login name.</param>
/// <param name="Email">Email address.</param>
/// <param name="FullName">Display name.</param>
/// <param name="Roles">Assigned role codes.</param>
/// <param name="MfaRequired">Whether the current session still needs MFA.</param>
/// <param name="EnrollmentRequired">Whether the user must enroll an MFA method.</param>
/// <param name="Factors">Enrolled MFA factors when a challenge is still required.</param>
public sealed record MeResponse(
    string Id,
    string UserName,
    string? Email,
    string? FullName,
    IReadOnlyList<string> Roles,
    bool MfaRequired = false,
    bool EnrollmentRequired = false,
    IReadOnlyList<FactorOption>? Factors = null);

/// <summary>SYS_UserSetting row for the signed-in user.</summary>
public sealed class UserSettingDto
{
    /// <summary>Setting identifier.</summary>
    public int Id { get; set; }

    /// <summary>Setting code.</summary>
    public string? Code { get; set; }

    /// <summary>Stored value, usually JSON text.</summary>
    public string? Value { get; set; }

    /// <summary>Owner email.</summary>
    public string? Email { get; set; }
}

/// <summary>Save payload for one signed-in user setting.</summary>
/// <param name="Id">Existing setting identifier, if any.</param>
/// <param name="Code">Setting code.</param>
/// <param name="Value">Stored value.</param>
public sealed record SaveUserSettingRequest(int Id, string? Code, string? Value);

/// <summary>Feature row used to build the signed-in menu.</summary>
public sealed class MenuFormDto
{
    /// <summary>Form identifier.</summary>
    public int Id { get; set; }

    /// <summary>Parent form identifier.</summary>
    public int? IDParent { get; set; }

    /// <summary>Route code.</summary>
    public string? Code { get; set; }

    /// <summary>Display name.</summary>
    public string? Name { get; set; }

    /// <summary>Remark.</summary>
    public string? Remark { get; set; }

    /// <summary>Menu sort order.</summary>
    public int? Sort { get; set; }

    /// <summary>Form type.</summary>
    public int Type { get; set; }

    /// <summary>Menu icon.</summary>
    public string? Icon { get; set; }

    /// <summary>Whether the form is disabled.</summary>
    public bool IsDisabled { get; set; }

    /// <summary>Effective data scope for this Feature.</summary>
    public string? Scope { get; set; }

    /// <summary>Comma-separated highest branch identifiers.</summary>
    public string? DataBranches { get; set; }
}

/// <summary>Password sign-in result. Tokens are issued after the password is accepted so the client can load the application; MFA may still be pending.</summary>
/// <param name="MfaRequired">Whether the client must complete MFA.</param>
/// <param name="EnrollmentRequired">Whether the user must enroll an MFA method.</param>
/// <param name="Tokens">Issued tokens when sign-in completed.</param>
/// <param name="PreAuthToken">Pre-auth token when MFA is required.</param>
/// <param name="ExpiresAt">Pre-auth expiry.</param>
/// <param name="Factors">Available MFA factors when MFA is required.</param>
public sealed record LoginResponse(
    bool MfaRequired,
    bool EnrollmentRequired,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TokenResponse? Tokens = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PreAuthToken = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ExpiresAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FactorOption>? Factors = null);

/// <summary>Liveness or readiness payload.</summary>
/// <param name="Status">Process or readiness status.</param>
public sealed record HealthStatusResponse(string Status);
