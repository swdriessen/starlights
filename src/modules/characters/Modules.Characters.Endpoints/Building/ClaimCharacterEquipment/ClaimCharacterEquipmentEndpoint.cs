using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.ClaimCharacterEquipment;

internal static class ClaimCharacterEquipmentEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/equipment-claims", (Guid characterId, ClaimCharacterEquipmentRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("ClaimCharacterEquipment").WithSummary("Acquire a selected starting package once, independently of the Choice.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
