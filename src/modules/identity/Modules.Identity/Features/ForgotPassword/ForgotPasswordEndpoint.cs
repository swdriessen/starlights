using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.ForgotPassword;

internal static class ForgotPasswordEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/forgot-password", async (
            ForgotPasswordRequest request, IPasswordRecovery accounts, CancellationToken cancellationToken) =>
        {
            await accounts.RequestAsync(request.Email, cancellationToken);
            return TypedResults.Accepted((string?)null);
        }).AllowAnonymous().WithAccountLimits().WithName("ForgotPassword")
            .WithSummary("Request a password reset link.")
            .WithDescription("Always returns 202 for a well-formed request, whether or not the address is registered.")
            .ProducesValidationProblem();
    }
}
