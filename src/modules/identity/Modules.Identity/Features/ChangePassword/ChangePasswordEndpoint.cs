using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.ChangePassword;

internal static class ChangePasswordEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/change-password", async Task<Results<NoContent, ValidationProblem>> (
            ChangePasswordRequest request, IAccountChanges accounts, CancellationToken cancellationToken) =>
        {
            var errors = await accounts.ChangePasswordAsync(
                request.CurrentPassword, request.NewPassword, cancellationToken);
            return errors.HasErrors ? TypedResults.ValidationProblem(errors.Fields) : TypedResults.NoContent();
        }).RequireAuthorization().WithAccountLimits().WithName("ChangePassword")
            .WithSummary("Change the current account's password and end its other sessions.");
    }
}
