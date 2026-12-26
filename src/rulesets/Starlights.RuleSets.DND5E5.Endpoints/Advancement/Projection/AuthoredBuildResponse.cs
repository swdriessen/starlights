using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// The saved authored advancement and current calculation evidence.
/// </summary>
public sealed record AuthoredBuildResponse(long Revision, CharacterContentBinding Content,
    IReadOnlyList<AuthoredClassEntry> Entries, IReadOnlyList<AuthoredHitPointGain> Gains,
    AuthoredLevelOptions? Options, int? HitPoints, IReadOnlyList<EligibilityReason> Issues);
