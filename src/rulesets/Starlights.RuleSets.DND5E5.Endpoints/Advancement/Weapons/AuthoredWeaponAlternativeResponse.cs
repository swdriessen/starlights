using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A conditional effect that does not alter ordinary attack totals.
/// </summary>
public sealed record AuthoredWeaponAlternativeResponse(
    [property: JsonRequired] string Kind, [property: JsonRequired] string Source,
    [property: JsonRequired] string Condition, [property: JsonRequired] string Description);
