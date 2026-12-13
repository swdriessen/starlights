using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;

internal static class CreateCharacterEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("", async (CreateCharacterRequest request, ICharacterWorkflows workflows, CancellationToken cancellationToken) =>
        {
            var id = await workflows.CreateAsync(request, cancellationToken);
            return TypedResults.Created($"/api/characters/{id}", new CreateCharacterResponse(id));
        }).WithName("CreateCharacter").WithSummary("Create and durably initialize an owned Character.")
            .WithDescription("Commits the selected Ruleset's initial composition and exact content binding atomically. No sheet is calculated.")
            .ProducesProblem(400).Produces(401);
    }
}
