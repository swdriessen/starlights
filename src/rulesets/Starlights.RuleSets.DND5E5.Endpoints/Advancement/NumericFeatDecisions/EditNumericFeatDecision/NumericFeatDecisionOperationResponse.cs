using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Original acceptance revision and current authoritative projection.
/// </summary>
public sealed record NumericFeatDecisionOperationResponse(Guid OperationId, long AcceptedRevision,
    NumericFeatDecisionsResponse Build);
