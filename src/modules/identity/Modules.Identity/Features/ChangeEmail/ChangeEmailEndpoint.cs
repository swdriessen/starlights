using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.ChangeEmail;

internal static class ChangeEmailEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/change-email", async Task<Results<Accepted, ValidationProblem>> (
            ChangeEmailRequest request, IAccountChanges accounts, CancellationToken cancellationToken) =>
        {
            var errors = await accounts.RequestEmailChangeAsync(
                request.NewEmail, request.Password, cancellationToken);
            return errors.HasErrors ? TypedResults.ValidationProblem(errors.Fields) : TypedResults.Accepted((string?)null);
        }).RequireAuthorization().WithAccountLimits().WithName("ChangeEmail")
            .WithSummary("Send a confirmation link to a new email address.");
    }
}
