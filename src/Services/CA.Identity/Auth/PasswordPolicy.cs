using System.Text.RegularExpressions;

namespace CA.Identity.Auth;

/// <summary>
/// Password rules for Phase 0 login and future password changes.
/// </summary>
public sealed class PasswordPolicy
{
    private readonly PasswordPolicyOptions _options;

    public PasswordPolicy(PasswordPolicyOptions options)
    {
        _options = options;
    }

    public PasswordPolicyOptions Options => _options;

    /// <summary>Returns human-readable violations. Empty means the password is accepted.</summary>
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

    public bool IsValid(string? password) => Validate(password).Count == 0;

    private static bool HasRepeatedRun(string password, int runLength) =>
        Regex.IsMatch(password, $@"(.)\1{{{runLength - 1},}}");
}

public sealed class PasswordPolicyOptions
{
    public int MinLength { get; set; } = 8;

    public bool RequireUppercase { get; set; } = true;

    public bool RequireLowercase { get; set; } = true;

    public bool RequireDigit { get; set; } = true;

    public bool RequireNonAlphanumeric { get; set; } = true;

    public int MaxRepeatedChars { get; set; } = 3;
}
