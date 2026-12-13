using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.NumericFeatDecisions.EditNumericFeatDecision;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.NumericFeatDecisions.GetNumericFeatDecisions;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Registers owner-scoped NumericFeatDecisions routes.
/// </summary>
public static class NumericFeatDecisionEndpoints
{
    /// <summary>
    /// Maps the authenticated capability operations.
    /// </summary>
    public static void MapNumericFeatDecisions(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(NumericFeatDecisionEndpoints).FullName + ".Endpoints", true))
        {
            throw new InvalidOperationException("DND numeric feat decision endpoints are already mapped.");
        }

        var group = app.MapGroup("/api/characters/{characterId:guid}/numeric-feat-decisions")
            .RequireAuthorization().WithTags("DND numeric feat decisions");
        GetNumericFeatDecisionsEndpoint.Map(group);
        EditNumericFeatDecisionEndpoint.Map(group);
    }
}
