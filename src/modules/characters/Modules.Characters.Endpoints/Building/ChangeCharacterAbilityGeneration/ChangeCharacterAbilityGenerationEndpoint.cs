using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.ChangeCharacterAbilityGeneration;

internal static class ChangeCharacterAbilityGenerationEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/ability-generation", (Guid characterId, ChangeCharacterAbilityGenerationRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("ChangeCharacterAbilityGeneration").WithSummary("Change the generation method or confirm replacement application rolls.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
