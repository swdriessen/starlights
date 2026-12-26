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
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.NumericFeatDecisions.NumericFeatDecisionProjection;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.NumericFeatDecisions.GetNumericFeatDecisions;

internal static class GetNumericFeatDecisionsEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("", Read).WithName("GetDndNumericFeatDecisions")
            .Produces<NumericFeatDecisionsResponse>().Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> Read(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, DndAuthoredCapabilityDiscovery discovery,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        return provider is not { SupportsNumericFeatDecisions: true }
            ? Problem(409, "character.capability-unsupported")
            : Results.Ok(Project(state, provider));
    }
}
