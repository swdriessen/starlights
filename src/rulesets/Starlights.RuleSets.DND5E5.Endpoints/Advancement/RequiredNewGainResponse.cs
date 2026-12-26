using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>An unattained class level requiring an explicit gain method.</summary>
public sealed record RequiredNewGainResponse(
    [property: JsonRequired] int ClassLevel,
    [property: JsonRequired] IReadOnlyList<FixedGainMethodResponse> Methods);
