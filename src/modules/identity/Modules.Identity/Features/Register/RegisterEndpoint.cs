using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Features.Register;

internal static class RegisterEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/register", async Task<Results<Accepted, ValidationProblem, ProblemHttpResult>> (
            RegisterRequest request, IAccountRegistration accounts, CancellationToken cancellationToken) =>
        {
            if (!accounts.IsEnabled)
            {
                return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Registration is not available.");
            }

            var errors = await accounts.RegisterAsync(request.Username, request.Email, request.Password, cancellationToken);
            return errors.HasErrors ? TypedResults.ValidationProblem(errors.Fields) : TypedResults.Accepted((string?)null);
        }).AllowAnonymous().WithAccountLimits().WithName("Register")
            .WithSummary("Register an account and send a confirmation link.")
            .WithDescription("Reports an unavailable username. An already registered email address is not reported; its owner is told by email.")
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
