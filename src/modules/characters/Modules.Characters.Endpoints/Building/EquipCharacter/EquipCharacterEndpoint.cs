using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.EquipCharacter;

internal static class EquipCharacterEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/equipment", (Guid characterId, EquipCharacterRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("EquipCharacter").WithSummary("Allocate owned armor and a weapon.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
