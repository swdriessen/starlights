using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Modules.Characters.Endpoints.Middleware;

internal sealed class CharacterRequestExceptionHandler(ILogger<CharacterRequestExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is CharacterDependencyUnavailableException)
        {
            logger.LogWarning("Rejected Character decision because its implementation dependency is unavailable");
            await Conflict(context, new("urn:starlights:character:dependency-unavailable",
                "Character decision is unavailable.", 409,
                "The selected decision requires implementation support that is not available.",
                "character.dependency-unavailable"));
            return true;
        }

        if (exception is CharacterCapabilityEditConflictException capabilityConflict)
        {
            logger.LogWarning("Rejected Character capability edit with code {Code}", capabilityConflict.Code);
            await Conflict(context, new($"urn:starlights:{capabilityConflict.Code.Replace('.', ':')}",
                "Character capability edit unavailable.", 409,
                "Reload the current Character before reviewing this operation.", capabilityConflict.Code));
            return true;
        }

        if (exception is CharacterRevisionConflictException)
        {
            logger.LogWarning("Rejected stale or mismatched Character operation");
            await Conflict(context, new("urn:starlights:character:revision-conflict",
                "Character revision or operation conflict.", 409,
                "Reload the current Character before reapplying this input. Reuse an operation identity only with its original input.",
                "character.revision-conflict"));
            return true;
        }
        if (exception is CharacterContentUnavailableException)
        {
            logger.LogWarning("Character build request rejected because its exact content pin is unavailable");
            await Conflict(context, new("urn:starlights:character:content-unavailable",
                "Pinned Character content is unavailable.", 409,
                "The exact pinned content is unavailable; no replacement was selected.",
                "character.content-unavailable"));
            return true;
        }
        if (exception is CharacterBuildUnsupportedException or UnsupportedCharacterBuildException)
        {
            logger.LogWarning("Character build request rejected because the pinned binding is unsupported");
            await Conflict(context, new("urn:starlights:character:build-unsupported",
                "Character build is unsupported.", 409,
                "The pinned binding does not support this build operation.",
                "character.build-unsupported"));
            return true;
        }
        if (exception is InvalidCharacterStateException)
        {
            logger.LogWarning("Character build request rejected because saved state is invalid");
            await Conflict(context, new("urn:starlights:character:saved-state-invalid",
                "Saved Character state is invalid.", 409,
                "The saved Character cannot be read safely; no changes were made.",
                "character.saved-state-invalid"));
            return true;
        }
        if (exception is not CharacterRequestException invalid)
        {
            return false;
        }

        logger.LogWarning("Rejected Character request: {Reason}", invalid.Message);
        await Results.Problem(statusCode: 400, title: "Invalid Character request.", detail: invalid.Message)
            .ExecuteAsync(context);
        return true;
    }

    private static Task Conflict(HttpContext context, CharacterConflictProblem problem)
    {
        return Results.Json(problem, statusCode: StatusCodes.Status409Conflict,
                contentType: "application/problem+json").ExecuteAsync(context);
    }
}
