using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// The durable lifecycle result and current authored build.
/// </summary>
public sealed record AuthoredOperationResponse(Guid OperationId, string Lifecycle, long ExpectedRevision,
    long? AcceptedRevision, AuthoredBuildResponse Build, IReadOnlyList<AuthoredHitPointPreviewPayload.GainItem> PreviewGains);
