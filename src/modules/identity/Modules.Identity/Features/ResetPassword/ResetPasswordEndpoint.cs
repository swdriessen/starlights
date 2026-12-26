using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.ResetPassword;

internal static class ResetPasswordEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/reset-password", async Task<Results<NoContent, ValidationProblem>> (
            ResetPasswordRequest request, IPasswordRecovery accounts, CancellationToken cancellationToken) =>
        {
            var errors = await accounts.ResetAsync(
                request.UserId, AccountToken.Decode(request.Token), request.NewPassword, cancellationToken);
            return errors.HasErrors ? TypedResults.ValidationProblem(errors.Fields) : TypedResults.NoContent();
        }).AllowAnonymous().WithAccountLimits().WithName("ResetPassword")
            .WithSummary("Set a new password with an emailed token and end every session.");
    }
}
