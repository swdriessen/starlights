using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.AssignCharacterAbilities;

internal static class AssignCharacterAbilitiesEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/ability-scores", (Guid characterId, AssignCharacterAbilitiesRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("AssignCharacterAbilities").WithSummary("Record valid partial or complete inputs for the saved ability method.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
