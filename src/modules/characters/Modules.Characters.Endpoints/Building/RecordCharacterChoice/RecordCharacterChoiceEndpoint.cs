using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building.Editing;

namespace Starlights.Modules.Characters.Endpoints.Building.RecordCharacterChoice;

internal static class RecordCharacterChoiceEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/choices", (Guid characterId, RecordCharacterChoiceRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => CharacterBuildEditHandler.HandleAsync(characterId, request, workflows, cancellationToken))
            .WithName("RecordCharacterChoice").WithSummary("Record a revision-checked Selection answer.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
