using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.ResendConfirmation;

internal static class ResendConfirmationEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/resend-confirmation", async (
            ResendConfirmationRequest request, IAccountRegistration accounts, CancellationToken cancellationToken) =>
        {
            await accounts.ResendConfirmationAsync(request.Email, cancellationToken);
            return TypedResults.Accepted((string?)null);
        }).AllowAnonymous().WithAccountLimits().WithName("ResendConfirmation")
            .WithSummary("Request another email confirmation link.")
            .WithDescription("Always returns 202 for a well-formed request, whether or not the address is registered.")
            .ProducesValidationProblem();
    }
}
