using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Informational mastery for this exact pinned weapon, not execution of its combat effect.
/// </summary>
public sealed record DndWeaponMasteryResult(
    [property: JsonRequired] DndWeaponMasteryState State,
    [property: JsonRequired] DndWeaponMasteryKind? Effect,
    [property: JsonRequired] IReadOnlyList<DndWeaponMasterySource> Sources,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues);
