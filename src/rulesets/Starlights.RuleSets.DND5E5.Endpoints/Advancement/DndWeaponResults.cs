using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>One current owned-weapon offer.</summary>
public sealed record DndWieldOffer(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string ElementId,
    [property: JsonRequired] DndWieldOfferState State, [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons,
    [property: JsonRequired] IReadOnlyList<DndWieldChoice>? Choices,
    [property: JsonRequired] IReadOnlyList<string>? AutomaticHandIds);

/// <summary>One permitted hand set and its compatible declared uses.</summary>
public sealed record DndWieldChoice([property: JsonRequired] IReadOnlyList<string> HandIds,
    [property: JsonRequired] IReadOnlyList<DndWieldHand> Hands, [property: JsonRequired] IReadOnlyList<DndWieldUse> Uses);

/// <summary>A pinned hand identity and label.</summary>
public sealed record DndWieldHand([property: JsonRequired] string Id, [property: JsonRequired] string Label);

/// <summary>A pinned weapon use compatible with the offered hands.</summary>
public sealed record DndWieldUse([property: JsonRequired] string Id, [property: JsonRequired] string Label,
    [property: JsonRequired] DndAttackMode Mode);

/// <summary>A retained hand allocation and its current status.</summary>
public sealed record DndHandIntent([property: JsonRequired] string OwnedItemId,
    [property: JsonRequired] IReadOnlyList<string> HandIds, [property: JsonRequired] DndHandState State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);

/// <summary>A current weapon-use calculation with explicit provenance.</summary>
public sealed record DndWeaponAttack([property: JsonRequired] string OwnedItemId,
    [property: JsonRequired] string ElementId, [property: JsonRequired] string UseId,
    [property: JsonRequired] string Name, [property: JsonRequired] DndAttackMode Mode,
    [property: JsonRequired] DndAttackDelivery Delivery, [property: JsonRequired] int? ReachFeet,
    [property: JsonRequired] int? NormalRangeFeet, [property: JsonRequired] int? LongRangeFeet,
    [property: JsonRequired] DndPartialResults.ResultState State, [property: JsonRequired] int? ToHit,
    [property: JsonRequired] string? Damage, [property: JsonRequired] IReadOnlyList<DndAttackContribution> Contributions,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues,
    [property: JsonRequired] DndWeaponMasteryResult Mastery);

/// <summary>One attributed calculation input.</summary>
public sealed record DndAttackContribution([property: JsonRequired] DndAttackContributionKind Kind,
    [property: JsonRequired] string Source, [property: JsonRequired] int? Value);

/// <summary>Current offer availability.</summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndWieldOfferState>))]
public enum DndWieldOfferState { Available, Unavailable, Unresolved }

/// <summary>Current retained hand intent status.</summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndHandState>))]
public enum DndHandState { Active, Inactive, Invalid, Unresolved }

/// <summary>Declared attack mode.</summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndAttackMode>))]
public enum DndAttackMode { Melee, Ranged }

/// <summary>Declared attack delivery.</summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndAttackDelivery>))]
public enum DndAttackDelivery { Melee, Thrown, Ammunition }

/// <summary>Kind of attributed contribution.</summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndAttackContributionKind>))]
public enum DndAttackContributionKind { ItemUse, Ability, Proficiency, Feat }
