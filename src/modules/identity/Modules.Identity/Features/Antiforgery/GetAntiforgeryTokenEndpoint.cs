using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Starlights.Modules.Identity.Features.Antiforgery;

internal static class GetAntiforgeryTokenEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);

            var requestToken = tokens.RequestToken;
            if (requestToken is null)
            {
                throw new InvalidOperationException("No antiforgery token was generated.");
            }

            var headerName = tokens.HeaderName;
            if (headerName is null)
            {
                throw new InvalidOperationException("No antiforgery header was configured.");
            }

            return TypedResults.Ok(new AntiforgeryResponse(requestToken, headerName));
        })
            .AllowAnonymous()
            .WithName("GetAntiforgeryToken")
            .WithSummary("Get a token for the current browser session before an API write.");
    }
}
