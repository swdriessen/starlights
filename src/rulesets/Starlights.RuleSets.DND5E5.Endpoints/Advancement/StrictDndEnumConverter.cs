using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Writes DND wire enums as lowercase strings and rejects integer values.
/// </summary>
/// <typeparam name="TEnum">The DND-owned enum.</typeparam>
public sealed class StrictDndEnumConverter<TEnum>()
    : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false)
    where TEnum : struct, Enum;
