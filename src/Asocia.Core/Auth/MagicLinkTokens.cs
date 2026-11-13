using System.Security.Cryptography;
using System.Text;

namespace Asocia.Core.Auth;

// Formato de los enlaces magicos: 32 bytes aleatorios en base64url y su
// SHA-256 en hexadecimal. En la base de datos solo se guarda el hash.
public static class MagicLinkTokens
{
    public static string Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
