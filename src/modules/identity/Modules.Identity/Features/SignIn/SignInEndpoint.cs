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
            return await sessions.SignInAsync(request.Username, request.Password, cancellationToken) switch
            {
                SignInOutcome.Succeeded => TypedResults.NoContent(),
                SignInOutcome.EmailNotConfirmed => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden,
                    title: "Confirm your email address before signing in.",
                    extensions: new Dictionary<string, object?> { ["code"] = "email_not_confirmed" }),
                _ => TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized,
                    title: "Sign-in failed. Check your credentials or contact the operator.")
            };
        }).AllowAnonymous().WithName("SignIn")
            .WithSummary("Sign in with a username or email address.")
            .ProducesValidationProblem().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
