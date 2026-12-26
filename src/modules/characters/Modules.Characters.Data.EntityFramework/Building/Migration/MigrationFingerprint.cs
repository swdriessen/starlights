using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;

internal static class MigrationFingerprint
{
    internal static string Hash(params string?[] fields)
    {
        using var stream = new MemoryStream();
        Span<byte> length = stackalloc byte[4];
        foreach (var field in fields)
        {
            var bytes = field is null ? null : Encoding.UTF8.GetBytes(field);
            BinaryPrimitives.WriteInt32BigEndian(length, bytes?.Length ?? -1);
            stream.Write(length);
            if (bytes is not null)
            {
                stream.Write(bytes);
            }
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}
