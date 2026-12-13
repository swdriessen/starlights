using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.SetCharacterSources;

internal static class SetCharacterSourcesEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/sources", (Guid characterId, SetCharacterSourcesRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("SetCharacterSources").WithSummary("Persist optional filtering over authorized content Sources.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
