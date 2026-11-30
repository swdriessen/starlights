using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Revision- and pin-qualified fixed Fighter Hit Point options.</summary>
public sealed record AdvancementOptionsResponse(
    [property: JsonRequired] long SourceRevision,
    [property: JsonRequired] AdvancementContentResponse SourceContent,
    [property: JsonRequired] string CapabilityId,
    [property: JsonRequired] int CapabilityVersion,
    [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] int CurrentClassLevel,
    [property: JsonRequired] int TargetClassLevel,
    [property: JsonRequired] IReadOnlyList<int> RestoredClassLevels,
    [property: JsonRequired] IReadOnlyList<RequiredNewGainResponse> RequiredNewGains);
