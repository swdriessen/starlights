using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>One explicit selection of an offered fixed Hit Point gain.</summary>
public sealed record FighterFixedGainRequest(
    [property: JsonRequired] int ClassLevel,
    [property: JsonRequired, JsonConverter(typeof(FixedGainRequestMethodConverter))] FixedGainMethod Method);
