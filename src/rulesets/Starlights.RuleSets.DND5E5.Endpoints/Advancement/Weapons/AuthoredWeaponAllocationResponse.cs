using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A retained allocation and its current validity.
/// </summary>
public sealed record AuthoredWeaponAllocationResponse(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string UseId,
    [property: JsonRequired] IReadOnlyList<string> HandIds, [property: JsonRequired] bool Valid,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);
