using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.SaveCharacterDetails;

internal static class SaveCharacterDetailsEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/details", (Guid characterId, SaveCharacterDetailsRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("SaveCharacterDetails").WithSummary("Persist optional personal Character details.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
