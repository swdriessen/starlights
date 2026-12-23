using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.ConfirmEmailChange;

internal static class ConfirmEmailChangeEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/confirm-email-change", async Task<Results<NoContent, ValidationProblem>> (
            ConfirmEmailChangeRequest request, IAccountChanges accounts, CancellationToken cancellationToken) =>
        {
            var errors = await accounts.ConfirmEmailChangeAsync(
                request.UserId, request.NewEmail, AccountToken.Decode(request.Token), cancellationToken);
            return errors.HasErrors ? TypedResults.ValidationProblem(errors.Fields) : TypedResults.NoContent();
        }).AllowAnonymous().WithAccountLimits().WithName("ConfirmEmailChange")
            .WithSummary("Apply a new email address with its emailed token and end every session.");
    }
}
