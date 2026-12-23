using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.ConfirmEmail;

internal static class ConfirmEmailEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/confirm-email", async Task<Results<NoContent, ValidationProblem>> (
            ConfirmEmailRequest request, IAccountRegistration accounts, CancellationToken cancellationToken) =>
        {
            var errors = await accounts.ConfirmAsync(
                request.UserId, AccountToken.Decode(request.Token), request.Password, cancellationToken);
            return errors.HasErrors ? TypedResults.ValidationProblem(errors.Fields) : TypedResults.NoContent();
        }).AllowAnonymous().WithAccountLimits().WithName("ConfirmEmail")
            .WithSummary("Confirm a registration with its emailed token and password.");
    }
}
