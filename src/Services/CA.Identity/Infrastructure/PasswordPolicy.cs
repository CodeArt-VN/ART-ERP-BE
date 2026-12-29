using System.Text.RegularExpressions;

namespace CA.Identity.Infrastructure;

/// <summary>
/// Password rules for Phase 0 login and future password changes.
/// </summary>
public sealed class PasswordPolicy
{
    private readonly PasswordPolicyOptions _options;

    /// <summary>Creates the policy.</summary>
    /// <param name="options">Rules to enforce.</param>
    public PasswordPolicy(PasswordPolicyOptions options)
    {
        _options = options;
    }

    /// <summary>Rules enforced by this policy.</summary>
    public PasswordPolicyOptions Options => _options;

    /// <summary>Returns human-readable violations. Empty means the password is accepted.</summary>
    /// <param name="password">Candidate password.</param>
    /// <returns>The list of violations.</returns>
    public IReadOnlyList<string> Validate(string? password)
    {
        var errors = new List<string>();
        if (string.IsNullOrEmpty(password))
        {
            errors.Add("Password is required.");
            return errors;
        }

        if (password.Length < _options.MinLength)
        {
            errors.Add($"Password must be at least {_options.MinLength} characters.");
        }

        if (_options.RequireUppercase && !password.Any(char.IsUpper))
        {
            errors.Add("Password must contain an uppercase letter.");
        }

        if (_options.RequireLowercase && !password.Any(char.IsLower))
        {
            errors.Add("Password must contain a lowercase letter.");
        }

        if (_options.RequireDigit && !password.Any(char.IsDigit))
        {
            errors.Add("Password must contain a digit.");
        }

        if (_options.RequireNonAlphanumeric && password.All(char.IsLetterOrDigit))
        {
            errors.Add("Password must contain a non-alphanumeric character.");
        }

        if (_options.MaxRepeatedChars > 0 && HasRepeatedRun(password, _options.MaxRepeatedChars + 1))
        {
            errors.Add($"Password must not repeat the same character more than {_options.MaxRepeatedChars} times.");
        }

        return errors;
    }

    /// <summary>Checks whether a password satisfies the policy.</summary>
    /// <param name="password">Candidate password.</param>
    /// <returns><see langword="true"/> when there are no violations.</returns>
    public bool IsValid(string? password) => Validate(password).Count == 0;

    private static bool HasRepeatedRun(string password, int runLength) =>
        Regex.IsMatch(password, $@"(.)\1{{{runLength - 1},}}");
}

/// <summary>Password rules bound from the <c>PasswordPolicy</c> configuration section.</summary>
public sealed class PasswordPolicyOptions
{
    /// <summary>Minimum password length.</summary>
    public int MinLength { get; set; } = 8;

    /// <summary>Whether an uppercase letter is required.</summary>
    public bool RequireUppercase { get; set; } = true;

    /// <summary>Whether a lowercase letter is required.</summary>
    public bool RequireLowercase { get; set; } = true;

    /// <summary>Whether a digit is required.</summary>
    public bool RequireDigit { get; set; } = true;

    /// <summary>Whether a non-alphanumeric character is required.</summary>
    public bool RequireNonAlphanumeric { get; set; } = true;

    /// <summary>Maximum run of the same character. Zero or less disables the check.</summary>
    public int MaxRepeatedChars { get; set; } = 3;
}
