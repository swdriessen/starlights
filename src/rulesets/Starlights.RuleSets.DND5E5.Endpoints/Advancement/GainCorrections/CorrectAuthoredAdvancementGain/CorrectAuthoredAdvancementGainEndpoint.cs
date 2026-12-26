using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Operations.AuthoredAdvancementOperations;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Projection.AuthoredAdvancementProjection;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Requests.AuthoredAdvancementRequests;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.GainCorrections.CorrectAuthoredAdvancementGain;

internal static class CorrectAuthoredAdvancementGainEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/gains/corrections", Correct)
            .WithName("CorrectDndAuthoredAdvancementGain").Accepts<AuthoredGainCorrectionRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static Task<IResult> Correct(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        ICharacterBuildSnapshotProjector projector, IHitPointDieRoller roller,
        CancellationToken cancellationToken)
    {
        return SubmitCorrection(characterId, http, snapshots, edits, discovery, policies, projector,
            roller, preview: false, cancellationToken);
    }
}
