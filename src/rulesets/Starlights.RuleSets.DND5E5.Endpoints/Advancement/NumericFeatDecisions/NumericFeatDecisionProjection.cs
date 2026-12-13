using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.NumericFeatDecisions;

internal static class NumericFeatDecisionProjection
{
    internal static NumericFeatDecisionsResponse Project(CharacterEditState state,
        AuthoredAdvancementCapabilityProvider provider)
    {
        var build = state.Character.Build!;
        return new(state.Revision, build.Content, provider.ReadNumericFeatDecisions(build.Composition));
    }

    internal static IResult Problem(int status, string code)
    {
        return Results.Json(new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}",
            "Numeric feat decision request failed", status, "The requested operation could not be completed.", code),
            statusCode: status, contentType: "application/problem+json");
    }
}
