using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Data;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Characters.Endpoints;

internal sealed class CharacterOwnershipFilter(ICharacterOwnership ownership, ICurrentUser currentUser, ICharacterBuildStore builds) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (context.HttpContext.Request.RouteValues.TryGetValue("characterId", out var value)
            && Guid.TryParse(value?.ToString(), out var characterId))
        {
            var userId = currentUser.UserId;
            if (userId is not { } ownerId)
            {
                return Results.Unauthorized();
            }

            if (!await ownership.IsOwnerAsync(characterId, ownerId, context.HttpContext.RequestAborted))
            {
                return Results.NotFound();
            }
            var isBuilderRequest = context.HttpContext.Request.Path.StartsWithSegments("/api/characters")
                && context.HttpContext.Request.Path.Value?.Contains("/builder/", StringComparison.Ordinal) == true;
            if (await builds.IsInitializedAsync(characterId, context.HttpContext.RequestAborted))
            {
                return Results.Problem(statusCode: 409, title: "This operation is not supported for a Ruleset-based build.");
            }
        }
        return await next(context);
    }
}
