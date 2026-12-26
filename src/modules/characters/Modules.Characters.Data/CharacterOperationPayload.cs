using System.Security.Cryptography;
using System.Text;

namespace Starlights.Modules.Characters.Data;

/// <summary>Computes an opaque payload digest without interpreting capability-owned content.</summary>
public static class CharacterOperationPayload
{
    /// <summary>Returns the uppercase SHA-256 digest of the exact UTF-8 payload bytes.</summary>
    public static string Digest(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }
}
