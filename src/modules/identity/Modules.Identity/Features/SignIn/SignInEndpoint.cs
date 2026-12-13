using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Starlights.Modules.Identity.Features.SignIn;

internal static class SignInEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/sign-in", async Task<Results<NoContent, ProblemHttpResult>> (
            SignInRequest request, IIdentitySessions sessions, CancellationToken cancellationToken) =>
        {
            return await sessions.SignInAsync(request.Username, request.Password, cancellationToken)
                ? TypedResults.NoContent()
                : TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized,
                    title: "Sign-in failed. Check your credentials or contact the operator.");
        }).AllowAnonymous().WithName("SignIn")
            .WithSummary("Sign in to an operator-provisioned local account.")
            .ProducesValidationProblem().ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
