using System.Text.RegularExpressions;

namespace ART.ERP.TenantManagement.Data;

public static class TenantHostName
{
    private static readonly Regex Label = new("^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$", RegexOptions.Compiled);

    public static string Normalize(string? raw)
    {
        var value = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (value.StartsWith("https://", StringComparison.Ordinal))
        {
            value = value[8..];
        }
        else if (value.StartsWith("http://", StringComparison.Ordinal))
        {
            value = value[7..];
        }

        var slash = value.IndexOf('/');
        if (slash >= 0)
        {
            value = value[..slash];
        }

        value = value.Trim().TrimEnd('.');
        var colon = value.LastIndexOf(':');
        if (colon > 0 && value.IndexOf(']') < 0)
        {
            value = value[..colon];
        }

        return value;
    }

    public static bool IsValid(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Length > 253)
        {
            return false;
        }

        if (host == "localhost")
        {
            return true;
        }

        var labels = host.Split('.');
        if (labels.Length < 2)
        {
            return false;
        }

        return labels.All(label => label.Length is > 0 and <= 63 && Label.IsMatch(label));
    }

    public static bool IsLocal(string host) =>
        host == "localhost" || host == "127.0.0.1" || host.EndsWith(".localhost", StringComparison.Ordinal);
}
