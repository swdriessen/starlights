using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>One ordered method and optional reported die result for a newly gained Fighter level.</summary>
public sealed record FighterHitPointGainRequest(
    [property: JsonRequired] int ClassLevel,
    [property: JsonRequired] FighterHitPointGainMethod Method,
    [property: JsonRequired] int? RawInput);
