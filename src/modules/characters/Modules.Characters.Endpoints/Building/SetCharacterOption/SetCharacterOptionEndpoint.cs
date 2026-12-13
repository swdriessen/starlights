using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.SetCharacterOption;

internal static class SetCharacterOptionEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/character-options", (Guid characterId, SetCharacterOptionRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("SetCharacterOption").WithSummary("Set or clear an explicitly offered Character Option.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
