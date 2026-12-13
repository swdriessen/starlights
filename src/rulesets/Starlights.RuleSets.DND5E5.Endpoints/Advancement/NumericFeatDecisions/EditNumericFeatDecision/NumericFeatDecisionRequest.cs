using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A revision-qualified replacement or clear for one numeric decision.
/// </summary>
public sealed record NumericFeatDecisionRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] string DecisionId,
    [property: JsonRequired] IReadOnlyList<NumericFeatIncrease> Increases) : ICharacterCapabilityEditRequest;
