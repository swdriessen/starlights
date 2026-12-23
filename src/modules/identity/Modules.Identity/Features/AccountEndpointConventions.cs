using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Identity.Security;

namespace Starlights.Modules.Identity.Features;

internal static class AccountEndpointConventions
{
    internal static RouteHandlerBuilder WithAccountLimits(this RouteHandlerBuilder endpoint)
    {
        return endpoint.RequireRateLimiting(AccountRateLimiterPolicy.PolicyName)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
