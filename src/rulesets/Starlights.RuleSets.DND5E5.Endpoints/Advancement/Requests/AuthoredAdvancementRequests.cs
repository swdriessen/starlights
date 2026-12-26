using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.Requests;

internal static class AuthoredAdvancementRequests
{
    internal static bool Valid(AuthoredLevelRequest? request)
    {
        return request is not null && request.OperationId != Guid.Empty && request.ExpectedContent is not null
            && request.ExpectedRevision >= 0 && request.ExpectedRevision < long.MaxValue
            && request.EntryId != Guid.Empty && request.TargetLevel is >= 1 and <= 20
            && request.NewGains is not null && request.NewGains.Count <= 19
            && request.NewGains.All(gain => gain is not null && gain.AttainedLevel is >= 2 and <= 20
                && gain.Method is "fixed" or "physical-roll" or "application-roll");
    }

    internal static bool ValidCorrection(AuthoredGainCorrectionRequest? request)
    {
        return request is not null && request.OperationId != Guid.Empty
            && request.ExpectedContent is not null && request.ExpectedRevision >= 0
            && request.ExpectedRevision < long.MaxValue && request.GainId != Guid.Empty
            && request.Method is "fixed" or "physical-roll" or "application-roll";
    }

    internal static async Task<T?> Read<T>(HttpContext http, CancellationToken cancellationToken) where T : class
    {
        if (!http.Request.HasJsonContentType()) { return null; }
        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, cancellationToken);
        return AuthoredRequestParser.TryParse<T>(buffer.ToArray(), out var request) ? request : null;
    }

    internal static IResult Invalid()
    {
        return Problem(400, "character.invalid-hit-point-gains");
    }

    internal static IResult Unsupported()
    {
        return Problem(409, "character.capability-unsupported");
    }

    internal static IResult Problem(int status, string code)
    {
        return Results.Json(
            new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}", "Character advancement request failed", status,
                "The requested Character advancement operation could not be completed.", code),
            statusCode: status, contentType: "application/problem+json");
    }
}
