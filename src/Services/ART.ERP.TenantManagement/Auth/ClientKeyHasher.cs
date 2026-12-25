using System.Security.Cryptography;
using System.Text;

namespace ART.ERP.TenantManagement.Auth;

public static class ClientKeyHasher
{
    public static string Hash(string clientKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(clientKey));
        return Convert.ToHexString(bytes);
    }

    public static string NewClientKey()
    {
        return "tm_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    }

    public static string Prefix(string clientKey)
    {
        if (string.IsNullOrEmpty(clientKey))
        {
            return string.Empty;
        }

        return clientKey.Length <= 8 ? clientKey : clientKey[..8];
    }
}
