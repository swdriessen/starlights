using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;
using Starlights.Modules.Identity.Features.SignOut;

namespace Starlights.Modules.Identity.Features;

internal static class IdentityEndpoints
{
    internal static void MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity").WithTags("Identity");

        GetAntiforgeryTokenEndpoint.Map(group);
        SignInEndpoint.Map(group);
        GetSessionEndpoint.Map(group);
        SignOutEndpoint.Map(group);
    }
}
