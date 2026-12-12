using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Versioned, DND-owned explicit hand allocations retained as player intent.</summary>
public sealed record WeaponAllocationFacts
{
    /// <summary>Creates a structurally valid immutable allocation set.</summary>
    public WeaponAllocationFacts(int version, IReadOnlyList<Entry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (version != 1 || entries.Count > 2 || entries.Any(entry => entry is null)
            || entries.Select(entry => entry.OwnedItemId).Distinct(StringComparer.Ordinal).Count() != entries.Count
            || entries.SelectMany(entry => entry.HandIds).Distinct(StringComparer.Ordinal).Count()
                != entries.Sum(entry => entry.HandIds.Count))
        {
            throw new ArgumentException("The saved D&D weapon allocations are structurally invalid.", nameof(entries));
        }

        Version = version;
        Entries = Array.AsReadOnly(entries.Select(entry =>
                new Entry(entry.OwnedItemId, entry.UseId, entry.HandIds))
            .OrderBy(entry => entry.OwnedItemId, StringComparer.Ordinal).ToArray());
    }

    /// <summary>Gets the persisted schema version.</summary>
    [JsonPropertyName("version")]
    public int Version { get; }

    /// <summary>Gets the complete replacement allocation set.</summary>
    [JsonPropertyName("entries")]
    public IReadOnlyList<Entry> Entries { get; }

    /// <summary>One owned item, declared use and explicit set of permitted hands.</summary>
    public sealed record Entry
    {
        /// <summary>Creates one structurally valid immutable allocation entry.</summary>
        public Entry(string ownedItemId, string useId, IReadOnlyList<string> handIds)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ownedItemId);
            ArgumentException.ThrowIfNullOrWhiteSpace(useId);
            ArgumentNullException.ThrowIfNull(handIds);
            if (handIds.Count is < 1 or > 2 || handIds.Any(string.IsNullOrWhiteSpace)
                || handIds.Distinct(StringComparer.Ordinal).Count() != handIds.Count)
            {
                throw new ArgumentException("A weapon allocation must name one or two distinct hands.", nameof(handIds));
            }

            OwnedItemId = ownedItemId;
            UseId = useId;
            HandIds = Array.AsReadOnly(handIds.Order(StringComparer.Ordinal).ToArray());
        }

        /// <summary>Gets the uniquely owned receipt item identity.</summary>
        [JsonPropertyName("ownedItemId")]
        public string OwnedItemId { get; }

        /// <summary>Gets the declared use identity.</summary>
        [JsonPropertyName("useId")]
        public string UseId { get; }

        /// <summary>Gets the explicit permitted hand identities.</summary>
        [JsonPropertyName("handIds")]
        public IReadOnlyList<string> HandIds { get; }
    }
}
