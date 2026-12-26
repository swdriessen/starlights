using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Modules.Characters.Endpoints.Characters.GetCharacterDetails;

internal static class GetCharacterDetailsEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/{characterId:guid}", async Task<Results<Ok<GetCharacterDetailsResponse>, NotFound>> (
            Guid characterId, ICharacterWorkflows workflows, CancellationToken cancellationToken) =>
            await workflows.GetAsync(characterId, cancellationToken) is { } character
                ? TypedResults.Ok(character) : TypedResults.NotFound())
            .WithName("GetCharacter").WithSummary("Reopen an owned Character without reinitializing its saved state.")
            .Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
