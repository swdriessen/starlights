using System.Buffers.Binary;
using System.Text;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Encodes stable class Selection and answer-occurrence identities without relying on labels or hashes.
/// </summary>
public static class FighterChoiceIdentity
{
    private const string _selectionPrefix = "dnd5e5-s1.";
    private const string _answerPrefix = "dnd5e5-a1.";
    private static readonly UTF8Encoding _strictUtf8 = new(false, true);

    /// <summary>
    /// Encodes the entry, ordered grant path and local decision into an opaque Selection identity.
    /// </summary>
    public static string Selection(Guid entryId, IReadOnlyList<string> grantPath, string decisionId)
    {
        return Encode(_selectionPrefix, entryId, grantPath, decisionId, null);
    }

    /// <summary>
    /// Encodes a specific answer occurrence without conflating the same answer at another Selection.
    /// </summary>
    public static string Answer(Guid entryId, IReadOnlyList<string> grantPath, string decisionId, string answerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(answerId);
        return Encode(_answerPrefix, entryId, grantPath, decisionId, answerId);
    }

    /// <summary>
    /// Decodes a canonical Selection identity; content and activity still require pinned validation.
    /// </summary>
    public static bool TryReadSelection(string? value, out SelectionOrigin? origin)
    {
        origin = null;
        if (value is null || !value.StartsWith(_selectionPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var encoded = value[_selectionPrefix.Length..];
        if (encoded.Length == 0 || encoded.Length % 4 == 1
            || encoded.Any(character => !(character is >= 'A' and <= 'Z'
                or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')))
        {
            return false;
        }

        try
        {
            var bytes = Convert.FromBase64String(encoded.Replace('-', '+').Replace('_', '/')
                .PadRight((encoded.Length + 3) / 4 * 4, '='));
            if (Base64Url(bytes) != encoded)
            {
                return false;
            }

            var offset = 0;
            if (!ReadField(bytes, ref offset, out var entry)
                || !Guid.TryParseExact(entry, "D", out var entryId)
                || entryId == Guid.Empty || entry != entryId.ToString("D")
                || !ReadInt(bytes, ref offset, out var count)
                || count <= 0 || count > (bytes.Length - offset) / 4)
            {
                return false;
            }

            var path = new string[count];
            for (var index = 0; index < count; index++)
            {
                if (!ReadField(bytes, ref offset, out path[index]))
                {
                    return false;
                }
            }

            if (!ReadField(bytes, ref offset, out var decision) || offset != bytes.Length)
            {
                return false;
            }

            origin = new(entryId, Array.AsReadOnly(path), decision);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or DecoderFallbackException or OverflowException)
        {
            return false;
        }
    }

    /// <summary>
    /// Identifies the immutable persisted parent Selection tuple.
    /// </summary>
    public sealed record SelectionOrigin(Guid EntryId, IReadOnlyList<string> GrantPath, string DecisionId);

    private static string Encode(
        string prefix, Guid entryId, IReadOnlyList<string> grantPath, string decisionId, string? answerId)
    {
        ArgumentNullException.ThrowIfNull(grantPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(decisionId);
        if (entryId == Guid.Empty || grantPath.Count == 0 || grantPath.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A class Selection requires a valid entry and nonempty grant path.");
        }

        using var buffer = new MemoryStream();
        WriteField(buffer, entryId.ToString("D"));
        WriteInt(buffer, grantPath.Count);
        foreach (var segment in grantPath)
        {
            WriteField(buffer, segment);
        }

        WriteField(buffer, decisionId);
        if (answerId is not null)
        {
            WriteField(buffer, answerId);
        }

        return prefix + Base64Url(buffer.ToArray());
    }

    private static void WriteField(Stream stream, string value)
    {
        var bytes = _strictUtf8.GetBytes(value);
        WriteInt(stream, bytes.Length);
        stream.Write(bytes);
    }

    private static void WriteInt(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        stream.Write(bytes);
    }

    private static bool ReadInt(byte[] bytes, ref int offset, out int value)
    {
        value = 0;
        if (bytes.Length - offset < 4)
        {
            return false;
        }

        value = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset, 4));
        offset += 4;
        return true;
    }

    private static bool ReadField(byte[] bytes, ref int offset, out string value)
    {
        value = string.Empty;
        if (!ReadInt(bytes, ref offset, out var length) || length <= 0 || length > bytes.Length - offset)
        {
            return false;
        }

        value = _strictUtf8.GetString(bytes, offset, length);
        offset += length;
        return !string.IsNullOrWhiteSpace(value);
    }

    private static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
