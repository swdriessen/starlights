using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Versioned, authoritative facts for an authored single-class advancement capability.
/// </summary>
public sealed record AuthoredAdvancementFacts
{
    /// <summary>
    /// Creates an immutable snapshot of retained class entries and gains.
    /// </summary>
    [JsonConstructor]
    public AuthoredAdvancementFacts(
        int version, IReadOnlyList<AuthoredClassEntry> entries, IReadOnlyList<AuthoredHitPointGain> gains)
    {
        Version = version;
        Entries = entries is null ? null! : Array.AsReadOnly(entries.ToArray());
        Gains = gains is null ? null! : Array.AsReadOnly(gains.ToArray());
    }

    /// <summary>Gets the persisted facts version.</summary>
    public int Version { get; }

    /// <summary>Gets retained class entries, at most one of which is active.</summary>
    public IReadOnlyList<AuthoredClassEntry> Entries { get; }

    /// <summary>Gets retained per-level Hit Point gain facts.</summary>
    public IReadOnlyList<AuthoredHitPointGain> Gains { get; }

    /// <summary>Creates an empty supported facts snapshot.</summary>
    public static AuthoredAdvancementFacts Empty => new(1, [], []);

    /// <summary>
    /// Checks invariants that do not require the exact content declaration.
    /// </summary>
    public void ValidateStructure()
    {
        ValidateStructureForVersion(Version is 1 or 2 or 3 ? Version : 1);
    }

    // Structural validation alone is not transaction or content authority.
    internal void ValidateV2Structure()
    {
        ValidateStructureForVersion(2);
    }

    // The opaque decision key cannot represent distinct retained owners. Do
    // not let any class answer at that key apply under a different owner.
    // This compares evidence only; transaction validation supplies authority.
    internal bool AllowsClassOwner(string selectionId, AuthoredOwnerPath owner)
    {
        return Version < 2 || Entries.Where(entry => entry.SelectionId == selectionId)
            .All(entry => entry.OwnerEvidence is { } evidence && evidence.Path.SamePath(owner));
    }

    private void ValidateStructureForVersion(int version)
    {
        if (Version != version || Entries is null || Gains is null
            || Entries.Any(entry => entry is null || entry.EntryId == Guid.Empty
                || string.IsNullOrWhiteSpace(entry.ClassElementId)
                || string.IsNullOrWhiteSpace(entry.SelectionId)
                || (version == 1 ? entry.OwnerEvidence is not null : entry.OwnerEvidence is null)
                || (version < 3 ? entry.SourcePreviewOperationIds is not null
                    : entry.SourcePreviewOperationIds is null
                        || entry.SourcePreviewOperationIds.Any(id => id == Guid.Empty)
                        || !entry.SourcePreviewOperationIds.SequenceEqual(
                            entry.SourcePreviewOperationIds.Distinct().Order()))
                || entry.Level is < 1 or > 20)
            || Entries.Count(entry => entry.Active) > 1
            || Entries.Select(entry => entry.EntryId).Distinct().Count() != Entries.Count
            || Entries.Select(entry => (entry.SelectionId, entry.ClassElementId)).Distinct().Count() != Entries.Count
            || Gains.Any(gain => gain is null || gain.GainId == Guid.Empty || gain.EntryId == Guid.Empty
                || string.IsNullOrWhiteSpace(gain.GrantId) || string.IsNullOrWhiteSpace(gain.ElementId)
                || gain.AttainedLevel is < 1 or > 20
                || gain.Kind is not ("automatic-starting" or "fixed" or "physical-roll" or "application-roll")
                || gain.State is not ("pending" or "accepted")
                || !Entries.Any(entry => entry.EntryId == gain.EntryId)
                || (gain.State == "pending" && (gain.ModifierAtGain is not null || gain.AcceptedBase is not null))
                || (gain.State == "accepted" && (gain.ModifierAtGain is null || gain.AcceptedBase is null))
                || (version < 3 && gain.LastCorrectionOperationId is not null)
                || gain.LastCorrectionOperationId == Guid.Empty
                || gain.LastCorrectionOperationId.HasValue
                    && (gain.Kind == "automatic-starting"
                        || gain.RollOperationId != (gain.Kind == "application-roll"
                            ? gain.LastCorrectionOperationId : null))
                || (gain.Kind == "automatic-starting"
                    ? gain.AttainedLevel != 1 || gain.RawInput is not null || gain.RollOperationId is not null
                    : gain.AttainedLevel == 1 || gain.RawInput is null or < 1
                        || (gain.Kind == "application-roll") != gain.RollOperationId.HasValue)
                || gain.RollOperationId == Guid.Empty)
            || Gains.Select(gain => gain.GainId).Distinct().Count() != Gains.Count
            || Gains.Select(gain => (gain.EntryId, gain.GrantId, gain.AttainedLevel)).Distinct().Count() != Gains.Count
            || version == 3 && Entries.SelectMany(entry => entry.SourcePreviewOperationIds!)
                .Distinct().Count() != Entries.Sum(entry => entry.SourcePreviewOperationIds!.Count)
            || version == 3 && Gains.Where(gain => gain.LastCorrectionOperationId.HasValue)
                .Select(gain => gain.LastCorrectionOperationId!.Value).Distinct().Count()
                != Gains.Count(gain => gain.LastCorrectionOperationId.HasValue)
            || version == 3 && Entries.SelectMany(entry => entry.SourcePreviewOperationIds!)
                .Intersect(Gains.Where(gain => gain.LastCorrectionOperationId.HasValue)
                    .Select(gain => gain.LastCorrectionOperationId!.Value)).Any()
            || Entries.Any(entry => Gains.Count(gain => gain.EntryId == entry.EntryId
                && gain.Kind == "automatic-starting") != 1
                || Enumerable.Range(1, Math.Max(entry.Level,
                    Gains.Where(gain => gain.EntryId == entry.EntryId)
                        .Select(gain => gain.AttainedLevel).DefaultIfEmpty(0).Max()))
                    .Any(level => Gains.Count(gain => gain.EntryId == entry.EntryId
                        && gain.AttainedLevel == level) != 1))
            || version == 2 && Entries.Any(entry => entry.OwnerEvidence is { Kind: "legacy-validation-baseline" } baseline
                && !Gains.Any(gain => gain.EntryId == entry.EntryId && gain.Kind == "automatic-starting"
                    && gain.GrantId == baseline.GrantId && gain.ElementId == baseline.GrantTargetElementId)))
        {
            throw new InvalidSavedBuildCompositionException("Saved authored advancement facts are invalid.");
        }
    }
}
