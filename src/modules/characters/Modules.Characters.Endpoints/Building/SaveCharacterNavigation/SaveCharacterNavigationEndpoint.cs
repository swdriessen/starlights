using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.SaveCharacterNavigation;

internal static class SaveCharacterNavigationEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/navigation", (Guid characterId, SaveCharacterNavigationRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("SaveCharacterNavigation").WithSummary("Persist the owner's last-used Ruleset build stage.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
