using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A resolved or unresolved authored weapon attack.
/// </summary>
public sealed record AuthoredWeaponAttackResponse(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string UseId,
    [property: JsonRequired] string Name, [property: JsonRequired] string State,
    [property: JsonRequired] int? ToHit, [property: JsonRequired] string? Damage,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAlternativeResponse> Alternatives);
