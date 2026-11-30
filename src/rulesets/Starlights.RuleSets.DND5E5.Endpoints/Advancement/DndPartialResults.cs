using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Current-revision independent F05 results; arrays are null until processing is ready.
/// </summary>
public sealed record DndPartialResults(
    [property: JsonRequired] long CalculationRevision,
    [property: JsonRequired] DndPartialResults.ProcessingStatus CalculationStatus,
    [property: JsonRequired] IReadOnlyList<DndPartialResults.Statistic>? Statistics,
    [property: JsonRequired] IReadOnlyList<DndPartialResults.Entry>? Entries)
{
    /// <summary>Weapon-use calculations, present only for the weapon binding.</summary>
    public IReadOnlyList<DndWeaponAttack>? WeaponAttacks { get; init; }

    /// <summary>Retained hand allocations, present only for the weapon binding.</summary>
    public IReadOnlyList<DndHandIntent>? HandIntents { get; init; }

    /// <summary>Owned-weapon hand offers, present only for the weapon binding.</summary>
    public IReadOnlyList<DndWieldOffer>? WieldOffers { get; init; }

    /// <summary>
    /// Current Fighter feat-derived senses, not an exhaustive senses list.
    /// Present only on the exact 1.3.0 binding; null until processing is ready.
    /// </summary>
    public IReadOnlyList<FeatSense>? FeatSenses { get; init; }

    [JsonIgnore]
    internal bool IncludeWeaponFields { get; init; }

    [JsonIgnore]
    internal bool IncludeFeatSenseFields { get; init; }

    /// <summary>
    /// A sourced feat sense or an unresolved candidate.
    /// </summary>
    public sealed record FeatSense(
        [property: JsonRequired] string EffectId,
        [property: JsonRequired] SenseKind Kind,
        [property: JsonRequired] ResultState State,
        [property: JsonRequired] int? RangeFeet,
        [property: JsonRequired] IReadOnlyList<string> Sources,
        [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues);

    /// <summary>
    /// Supported feat-derived sense kinds.
    /// </summary>
    [JsonConverter(typeof(StrictDndEnumConverter<SenseKind>))]
    public enum SenseKind
    {
        /// <summary>
        /// Truesight.
        /// </summary>
        Truesight
    }

    /// <summary>
    /// Durable processing state.
    /// </summary>
    [JsonConverter(typeof(StrictDndEnumConverter<ProcessingStatus>))]
    public enum ProcessingStatus
    {
        /// <summary>
        /// Processing is pending.
        /// </summary>
        Pending,

        /// <summary>
        /// Processing completed successfully.
        /// </summary>
        Ready,

        /// <summary>
        /// Processing failed.
        /// </summary>
        Failed
    }

    /// <summary>
    /// The two F05 semantic statistic roles.
    /// </summary>
    [JsonConverter(typeof(StrictDndEnumConverter<SemanticRole>))]
    public enum SemanticRole
    {
        /// <summary>
        /// The saved Character Level.
        /// </summary>
        CharacterLevel,

        /// <summary>
        /// The current maximum Hit Points.
        /// </summary>
        MaximumHitPoints
    }

    /// <summary>
    /// Whether a current result can be evaluated.
    /// </summary>
    [JsonConverter(typeof(StrictDndEnumConverter<ResultState>))]
    public enum ResultState
    {
        /// <summary>
        /// The current value is resolved.
        /// </summary>
        Resolved,

        /// <summary>
        /// A current dependency is unresolved.
        /// </summary>
        Unresolved
    }

    /// <summary>
    /// A numeric result and its current dependency reasons.
    /// </summary>
    public sealed record Statistic(
        [property: JsonRequired] string Id,
        [property: JsonRequired] string Name,
        [property: JsonRequired] SemanticRole? SemanticRole,
        [property: JsonRequired] ResultState State,
        [property: JsonRequired] int? Value,
        [property: JsonRequired] string? Unit,
        [property: JsonRequired] IReadOnlyList<string> Sources,
        [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues);

    /// <summary>
    /// An authored reminder and its current dependency reasons.
    /// </summary>
    public sealed record Entry(
        [property: JsonRequired] string Id,
        [property: JsonRequired] string Name,
        [property: JsonRequired] ResultState State,
        [property: JsonRequired] string? Description,
        [property: JsonRequired] string? Usage,
        [property: JsonRequired] IReadOnlyList<string> Sources,
        [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues);
}
