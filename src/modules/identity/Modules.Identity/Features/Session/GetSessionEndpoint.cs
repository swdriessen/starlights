using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Starlights.Modules.Identity.Features.Session;

internal static class GetSessionEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/session", (IIdentitySessions sessions) => TypedResults.Ok(sessions.GetSession()))
            .RequireAuthorization().WithName("GetSession")
            .WithSummary("Get the current account's stable identity.")
            .Produces(StatusCodes.Status401Unauthorized);
    }
}
