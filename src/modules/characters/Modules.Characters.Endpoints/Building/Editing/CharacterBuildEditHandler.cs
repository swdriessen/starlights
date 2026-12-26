using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Starlights.Modules.Characters.Endpoints.Building.Editing;

internal static class CharacterBuildEditHandler
{
    public static async Task<Results<Ok<CharacterBuildResponse>, NotFound>> HandleAsync(Guid characterId,
        ICharacterEditRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
    {
        return await workflows.EditAsync(characterId, request, cancellationToken) is { } snapshot ? TypedResults.Ok(snapshot) : TypedResults.NotFound();
    }
}
