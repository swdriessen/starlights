using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>An explicitly offered Hit Point gain method.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FixedGainMethod>))]
public enum FixedGainMethod
{
    /// <summary>The fixed amount declared by the pinned Fighter progression.</summary>
    [JsonStringEnumMemberName("fixed")]
    Fixed
}
