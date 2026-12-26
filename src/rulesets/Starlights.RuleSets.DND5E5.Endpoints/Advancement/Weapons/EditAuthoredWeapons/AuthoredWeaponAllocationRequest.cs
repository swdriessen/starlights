using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// One explicit item, use and hand-set in an allocation request.
/// </summary>
public sealed record AuthoredWeaponAllocationRequest(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string UseId,
    [property: JsonRequired] IReadOnlyList<string> HandIds);
