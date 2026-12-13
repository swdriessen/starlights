using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Original acceptance revision and current authoritative weapon view.
/// </summary>
public sealed record AuthoredWeaponOperationResponse(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] long AcceptedRevision, [property: JsonRequired] AuthoredWeaponsResponse Build);
