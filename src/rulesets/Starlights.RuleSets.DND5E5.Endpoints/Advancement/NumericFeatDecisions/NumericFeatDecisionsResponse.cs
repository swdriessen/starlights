using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Current numeric decisions for the exact pinned content.
/// </summary>
public sealed record NumericFeatDecisionsResponse(long Revision, CharacterContentBinding Content,
    IReadOnlyList<NumericFeatDecisionView> Decisions);
