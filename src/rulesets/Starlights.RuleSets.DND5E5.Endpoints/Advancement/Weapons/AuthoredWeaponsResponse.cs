using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Owned offers and currently retained, derived weapon state.
/// </summary>
public sealed record AuthoredWeaponsResponse(
    [property: JsonRequired] long Revision, [property: JsonRequired] CharacterContentBinding Content,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponOfferResponse> Offers,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAllocationResponse> Allocations,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAttackResponse> Attacks,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues);
