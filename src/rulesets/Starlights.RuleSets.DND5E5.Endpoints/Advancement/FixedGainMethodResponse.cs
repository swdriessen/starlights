using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>An offered method and its pinned raw gain.</summary>
public sealed record FixedGainMethodResponse(
    [property: JsonRequired] FixedGainMethod Method,
    [property: JsonRequired] string Label,
    [property: JsonRequired] int RawInput);
