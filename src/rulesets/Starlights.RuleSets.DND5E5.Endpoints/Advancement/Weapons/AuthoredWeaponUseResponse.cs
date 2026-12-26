using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// One use and its permitted hand sets.
/// </summary>
public sealed record AuthoredWeaponUseResponse(
    [property: JsonRequired] string UseId, [property: JsonRequired] string Label,
    [property: JsonRequired] IReadOnlyList<IReadOnlyList<string>> HandSets);
