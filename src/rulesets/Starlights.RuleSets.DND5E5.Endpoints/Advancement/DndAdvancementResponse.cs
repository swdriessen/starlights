using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Saved F05 class entries and gain history for one current snapshot.
/// </summary>
public sealed record DndAdvancementResponse(
    [property: JsonRequired] DndAdvancementResponse.AdvancementStatus Status,
    [property: JsonRequired] string CapabilityId,
    [property: JsonRequired] int CapabilityVersion,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons,
    [property: JsonRequired] int? CharacterLevel,
    [property: JsonRequired] IReadOnlyList<DndAdvancementResponse.Entry> Entries,
    [property: JsonRequired] IReadOnlyList<DndAdvancementResponse.Gain> Gains)
{
    /// <summary>
    /// The supported F05 advancement capability.
    /// </summary>
    [JsonConverter(typeof(StrictDndEnumConverter<AdvancementStatus>))]
    public enum AdvancementStatus
    {
        /// <summary>
        /// The exact F05 capability is supported.
        /// </summary>
        Supported
    }

    /// <summary>
    /// A durable class occurrence.
    /// </summary>
    public sealed record Entry(
        [property: JsonRequired] Guid EntryId,
        [property: JsonRequired] string ClassElementId,
        [property: JsonRequired] string Label,
        [property: JsonRequired] int Order,
        [property: JsonRequired] int ClassLevel,
        [property: JsonRequired] bool Active,
        [property: JsonRequired] bool IsPrimary);

    /// <summary>
    /// One immutable gain and its nullable current-revision contributions.
    /// </summary>
    public sealed record Gain(
        [property: JsonRequired] Guid GainId,
        [property: JsonRequired] Guid EntryId,
        [property: JsonRequired] int ClassLevel,
        [property: JsonRequired] FighterAdvancementFacts.HitPointGainRole Role,
        [property: JsonRequired] FighterAdvancementFacts.HitPointGainMethod Method,
        [property: JsonRequired] int RawInput,
        [property: JsonRequired] FighterAdvancementFacts.HitPointGainState State,
        [property: JsonRequired] GainActivity Activity,
        [property: JsonRequired] int? ConstitutionModifierAtGain,
        [property: JsonRequired] int? AcceptedBase,
        [property: JsonRequired] int? CurrentConstitutionModifier,
        [property: JsonRequired] int? CurrentAdjustment,
        [property: JsonRequired] int? CurrentContribution,
        [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues);

    /// <summary>
    /// Whether a gain's granting level is currently active.
    /// </summary>
    [JsonConverter(typeof(StrictDndEnumConverter<GainActivity>))]
    public enum GainActivity
    {
        /// <summary>
        /// The granting level is active.
        /// </summary>
        Active,
        /// <summary>
        /// The granting level has been retained but is dormant.
        /// </summary>
        Dormant
    }
}
