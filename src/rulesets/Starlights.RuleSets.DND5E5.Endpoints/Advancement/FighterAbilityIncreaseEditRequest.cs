using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>A revision- and pin-qualified numeric feat child decision.</summary>
public sealed record FighterAbilityIncreaseEditRequest(
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] string SelectionId,
    [property: JsonRequired] string FeatId,
    [property: JsonRequired] string ChildDecisionId,
    [property: JsonRequired] IReadOnlyList<FighterAbilityIncreaseRequest> Increases) : ICharacterCapabilityEditRequest
{
    Guid ICharacterEditRequest.OperationId
        => OperationId != Guid.Empty ? OperationId
            : throw new ArgumentException("A valid operation identity is required.", "request");

    long ICharacterEditRequest.ExpectedRevision
        => ExpectedRevision is >= 0 and < long.MaxValue ? ExpectedRevision
            : throw new ArgumentException("A valid expected revision is required.", "request");

    internal bool TryCreateCommand(out FighterAbilityIncreaseCommand? command)
    {
        command = null;
        if (Increases is null || Increases.Any(increase => increase is null))
        {
            return false;
        }

        // Parent, amount and allowed Ability validation must follow receipt comparison.
        command = new FighterAbilityIncreaseCommand(SelectionId, FeatId, ChildDecisionId,
            Array.AsReadOnly(Increases.Select(increase =>
                new FighterAdvancementFacts.AbilityIncrease(increase.AbilityId, increase.Amount)).ToArray()));
        return true;
    }
}
