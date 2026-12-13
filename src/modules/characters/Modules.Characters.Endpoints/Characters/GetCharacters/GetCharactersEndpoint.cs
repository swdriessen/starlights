using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Modules.Characters.Endpoints.Characters.GetCharacters;

internal static class GetCharactersEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("", async Task<Results<Ok<GetCharactersResponse>, ProblemHttpResult>> (
            ICharacterWorkflows workflows, CancellationToken cancellationToken, int offset = 0) =>
        {
            if (offset < 0 || offset > int.MaxValue - 50)
            {
                return TypedResults.Problem(statusCode: 400, title: "The Character offset is outside the supported range.");
            }

            return TypedResults.Ok(await workflows.ListAsync(offset, cancellationToken));
        }).WithName("ListCharacters").WithSummary("List a page of the authenticated owner's Characters.").Produces(401);
    }
}
