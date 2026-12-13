using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Starlights.Modules.Identity.Features.SignOut;

internal static class SignOutEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/sign-out", async (IIdentitySessions sessions, CancellationToken cancellationToken) =>
        {
            await sessions.SignOutAsync(cancellationToken);
            return TypedResults.NoContent();
        }).RequireAuthorization().WithName("SignOut")
            .WithSummary("End the current browser session.")
            .ProducesProblem(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status401Unauthorized);
    }
}
