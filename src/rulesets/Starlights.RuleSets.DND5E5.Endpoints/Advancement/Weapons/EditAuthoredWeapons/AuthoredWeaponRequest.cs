using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A revision-qualified replacement of the complete allocation set.
/// </summary>
public sealed record AuthoredWeaponRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAllocationRequest> Allocations) : ICharacterCapabilityEditRequest;
