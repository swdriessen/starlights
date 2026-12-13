using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.GainCorrections.CorrectAuthoredAdvancementGain;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.GainCorrections.PreviewAuthoredAdvancementGainCorrection;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.Gains.EditAuthoredAdvancementGains;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.Gains.PreviewAuthoredAdvancementGains;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.GetAuthoredAdvancementBuild;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.GetAuthoredAdvancementOptions;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.Operations.CancelAuthoredAdvancement;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.Operations.ConfirmAuthoredAdvancement;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Owner-scoped authored advancement routes using the shared operation coordinator.
/// </summary>
public static class AuthoredAdvancementEndpoints
{
    /// <summary>
    /// Maps the authenticated authored advancement operations.
    /// </summary>
    public static void MapAuthoredAdvancement(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(AuthoredAdvancementEndpoints).FullName + ".Endpoints", true))
        {
            throw new InvalidOperationException("DND authored advancement endpoints are already mapped.");
        }

        var group = app.MapGroup("/api/characters/{characterId:guid}/authored-advancement")
            .RequireAuthorization().WithTags("DND authored advancement");
        GetAuthoredAdvancementBuildEndpoint.Map(group);
        GetAuthoredAdvancementOptionsEndpoint.Map(group);
        EditAuthoredAdvancementGainsEndpoint.Map(group);
        PreviewAuthoredAdvancementGainsEndpoint.Map(group);
        CorrectAuthoredAdvancementGainEndpoint.Map(group);
        PreviewAuthoredAdvancementGainCorrectionEndpoint.Map(group);
        ConfirmAuthoredAdvancementEndpoint.Map(group);
        CancelAuthoredAdvancementEndpoint.Map(group);
    }

    internal sealed class AuthoredOptionsMetadata;
}
