using System.ComponentModel.DataAnnotations;

namespace CA.Identity.Features.User;

/// <summary>User row of <c>dbo.tbl_ID_User</c>. <c>Id</c> is nvarchar(128).</summary>
public sealed class UserDto
{
    /// <summary>User identifier.</summary>
    [MaxLength(128)]
    public string Id { get; set; } = string.Empty;

    /// <summary>Login name.</summary>
    [MaxLength(256)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>Normalized login name.</summary>
    [MaxLength(256)]
    public string NormalizedUserName { get; set; } = string.Empty;

    /// <summary>Email address.</summary>
    [MaxLength(256)]
    public string? Email { get; set; }

    /// <summary>Normalized email address.</summary>
    [MaxLength(256)]
    public string? NormalizedEmail { get; set; }

    /// <summary>Whether the email is confirmed.</summary>
    public bool EmailConfirmed { get; set; }

    /// <summary>Phone number.</summary>
    [MaxLength(32)]
    public string? PhoneNumber { get; set; }

    /// <summary>Display name.</summary>
    [MaxLength(256)]
    public string? FullName { get; set; }

    /// <summary>Whether the user must change the password at next sign-in.</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>Whether the account can sign in.</summary>
    public bool IsActive { get; set; }

    /// <summary>Whether the account is a super admin.</summary>
    public bool IsSuperAdmin { get; set; }

    /// <summary>Whether MFA is required.</summary>
    public bool MfaRequired { get; set; }

    /// <summary>Last successful login in UTC.</summary>
    public DateTime? LastLoginAtUtc { get; set; }

    /// <summary>Whether the row is disabled.</summary>
    public bool IsDisabled { get; set; }

    /// <summary>Whether the row is deleted.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Created by.</summary>
    public string? CreatedBy { get; set; }

    /// <summary>Created date.</summary>
    public DateTime CreatedDate { get; set; }

    /// <summary>Modified by.</summary>
    public string? ModifiedBy { get; set; }

    /// <summary>Modified date.</summary>
    public DateTime ModifiedDate { get; set; }
}

/// <summary>Fields accepted when creating or updating a user.</summary>
/// <param name="Id">Optional identifier. Generated when omitted on create.</param>
/// <param name="UserName">Login name.</param>
/// <param name="Email">Email address.</param>
/// <param name="PhoneNumber">Phone number.</param>
/// <param name="FullName">Display name.</param>
/// <param name="Password">Plain password. Never stored.</param>
/// <param name="IsActive">Whether the account can sign in.</param>
/// <param name="MfaRequired">Whether MFA is required.</param>
public sealed record UserWriteRequest(
    string? Id,
    string? UserName,
    string? Email,
    string? PhoneNumber,
    string? FullName,
    string? Password,
    bool? IsActive,
    bool? MfaRequired)
{
    /// <summary>Describes the request without revealing the password.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"UserWriteRequest {{ UserName = {UserName} }}";
}

/// <summary>Validation or business error returned by custom user and role actions.</summary>
/// <param name="Detail">Human-readable error message.</param>
public sealed record ErrorDetailResponse(string Detail);

/// <summary>Password payload for reset and change.</summary>
/// <param name="Password">New password.</param>
/// <param name="OldPassword">Current password, required for self-service change.</param>
/// <param name="NewPassword">Replacement password for self-service change.</param>
public sealed record PasswordRequest(string? Password = null, string? OldPassword = null, string? NewPassword = null)
{
    /// <summary>Describes the request without revealing secrets.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(PasswordRequest);
}
