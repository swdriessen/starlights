using System.Security.Cryptography;
using System.Text;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class FighterMigrationIdentity
{
    private static readonly Guid _namespace = Guid.Parse("e372d3e2-54e6-55fa-b56a-b563cf80bb64");

    internal static (Guid EntryId, Guid BaselineId) ForCharacter(Guid characterId)
    {
        if (characterId == Guid.Empty)
        {
            throw new ArgumentException("A migration requires a Character identity.", nameof(characterId));
        }

        var prefix = "starlights:us04:source=srd-5.2.1@0.2.0=>target=srd-5.2.1-f05@1.3.0"
            + $":character={characterId:D}";
        return (Create(prefix + ":entry:fighter:v1"), Create(prefix + ":migration-baseline:v1"));
    }

    private static Guid Create(string name)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var input = new byte[16 + nameBytes.Length];
        _namespace.TryWriteBytes(input.AsSpan(0, 16), bigEndian: true, out _);
        nameBytes.CopyTo(input.AsSpan(16));
        // UUIDv5 specifies SHA-1; the hash identifies a deterministic name, not a security credential.
        var hash = SHA1.HashData(input);
        hash[6] = (byte)((hash[6] & 0x0f) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}
