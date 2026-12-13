using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Represents an exact Semantic Version 2.0.0 value and its precedence.
/// </summary>
public sealed class SemanticVersion : IComparable<SemanticVersion>
{
    private readonly BigInteger _major;
    private readonly BigInteger _minor;
    private readonly BigInteger _patch;
    private readonly string[] _prerelease;

    private SemanticVersion(string value, BigInteger major, BigInteger minor, BigInteger patch,
        string[] prerelease)
    {
        Value = value;
        _major = major;
        _minor = minor;
        _patch = patch;
        _prerelease = prerelease;
    }

    /// <summary>
    /// Gets the exact version string used to construct this value.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Parses an exact Semantic Version 2.0.0 value.
    /// </summary>
    /// <param name="value">The version string.</param>
    /// <returns>The parsed version.</returns>
    /// <exception cref="ArgumentException">The string is not a valid semantic version.</exception>
    public static SemanticVersion Parse(string value)
    {
        if (!TryParse(value, out var version))
        {
            throw new ArgumentException("An exact semantic version is required.", nameof(value));
        }

        return version;
    }

    /// <summary>
    /// Attempts to parse an exact Semantic Version 2.0.0 value.
    /// </summary>
    /// <param name="value">The version string.</param>
    /// <param name="version">The parsed value, when valid.</param>
    /// <returns><see langword="true"/> when the string is a valid semantic version.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out SemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var plus = value.IndexOf('+');
        if (plus != value.LastIndexOf('+'))
        {
            return false;
        }

        var beforeMetadata = plus < 0 ? value : value[..plus];
        if (plus >= 0 && !ValidIdentifiers(value[(plus + 1)..], requireNonNumeric: false))
        {
            return false;
        }

        var hyphen = beforeMetadata.IndexOf('-');
        var core = hyphen < 0 ? beforeMetadata : beforeMetadata[..hyphen];
        var prerelease = hyphen < 0 ? [] : beforeMetadata[(hyphen + 1)..].Split('.');
        if (hyphen >= 0 && !ValidIdentifiers(beforeMetadata[(hyphen + 1)..], requireNonNumeric: true))
        {
            return false;
        }

        var coreParts = core.Split('.');
        if (coreParts.Length != 3
            || !ValidNumericCorePart(coreParts[0])
            || !ValidNumericCorePart(coreParts[1])
            || !ValidNumericCorePart(coreParts[2]))
        {
            return false;
        }

        version = new SemanticVersion(value,
            BigInteger.Parse(coreParts[0], NumberStyles.None, CultureInfo.InvariantCulture),
            BigInteger.Parse(coreParts[1], NumberStyles.None, CultureInfo.InvariantCulture),
            BigInteger.Parse(coreParts[2], NumberStyles.None, CultureInfo.InvariantCulture),
            prerelease);
        return true;
    }

    /// <summary>
    /// Compares semantic precedence, ignoring build metadata.
    /// </summary>
    /// <param name="other">The other semantic version.</param>
    /// <returns>A value indicating relative precedence.</returns>
    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var comparison = _major.CompareTo(other._major);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = _minor.CompareTo(other._minor);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = _patch.CompareTo(other._patch);
        if (comparison != 0)
        {
            return comparison;
        }

        if (_prerelease.Length == 0 || other._prerelease.Length == 0)
        {
            return _prerelease.Length.CompareTo(other._prerelease.Length) * -1;
        }

        for (var index = 0; index < Math.Min(_prerelease.Length, other._prerelease.Length); index++)
        {
            var left = _prerelease[index];
            var right = other._prerelease[index];
            var leftNumeric = IsNumericIdentifier(left);
            var rightNumeric = IsNumericIdentifier(right);
            if (leftNumeric && rightNumeric)
            {
                comparison = BigInteger.Parse(left, NumberStyles.None, CultureInfo.InvariantCulture)
                    .CompareTo(BigInteger.Parse(right, NumberStyles.None, CultureInfo.InvariantCulture));
            }
            else if (leftNumeric != rightNumeric)
            {
                comparison = leftNumeric ? -1 : 1;
            }
            else
            {
                comparison = string.Compare(left, right, StringComparison.Ordinal);
            }

            if (comparison != 0)
            {
                return comparison;
            }
        }

        return _prerelease.Length.CompareTo(other._prerelease.Length);
    }

    private static bool ValidNumericCorePart(string value)
    {
        return value.Length > 0
        && (value.Length == 1 || value[0] != '0')
        && value.All(IsAsciiDigit);
    }

    private static bool ValidIdentifiers(string value, bool requireNonNumeric)
    {
        if (value.Length == 0)
        {
            return false;
        }

        var identifiers = value.Split('.');
        foreach (var identifier in identifiers)
        {
            if (identifier.Length == 0 || !identifier.All(IsAsciiIdentifierCharacter))
            {
                return false;
            }

            if (requireNonNumeric && IsNumericIdentifier(identifier)
                && identifier.Length > 1 && identifier[0] == '0')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsNumericIdentifier(string value)
    {
        return value.All(IsAsciiDigit);
    }

    private static bool IsAsciiIdentifierCharacter(char value)
    {
        return IsAsciiDigit(value) || value is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '-';
    }

    private static bool IsAsciiDigit(char value)
    {
        return value is >= '0' and <= '9';
    }
}
