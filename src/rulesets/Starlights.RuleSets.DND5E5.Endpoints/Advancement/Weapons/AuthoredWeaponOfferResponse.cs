using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// One owned weapon offer.
/// </summary>
public sealed record AuthoredWeaponOfferResponse(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponUseResponse> Uses);
