using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Starlights.Modules.Characters.Endpoints.Building.GetCharacterBuild;

internal static class GetCharacterBuildEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/build", async Task<Results<Ok<CharacterBuildResponse>, NotFound>> (
            Guid characterId, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken) =>
            await workflows.GetAsync(characterId, cancellationToken) is { } snapshot ? TypedResults.Ok(snapshot) : TypedResults.NotFound())
            .WithName("GetCharacterBuild").WithSummary("Read the owned Character's authoritative revision and build status.")
            .Produces(401).ProducesProblem(400)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
