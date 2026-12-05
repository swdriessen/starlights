using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class FighterMigrationBaselineJson
{
    internal static JsonElement Write(FighterMigrationBaseline baseline, JsonSerializerOptions options)
    {
        baseline.Validate();
        return JsonSerializer.SerializeToElement(baseline, StrictOptions(options));
    }

    internal static FighterMigrationBaseline Read(JsonElement element, JsonSerializerOptions options)
    {
        var resolutionName = options.PropertyNamingPolicy?.ConvertName(nameof(FighterMigrationBaseline.Resolution))
            ?? nameof(FighterMigrationBaseline.Resolution);
        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(resolutionName, out var resolution)
            && resolution.ValueKind == JsonValueKind.Null)
        {
            throw new JsonException("Saved Fighter migration resolution cannot be explicitly null.");
        }

        FighterMigrationBaseline baseline;
        try
        {
            baseline = element.Deserialize<FighterMigrationBaseline>(StrictOptions(options))
                ?? throw new JsonException("The saved Fighter migration baseline cannot be null.");
        }
        catch (ArgumentException exception)
        {
            throw new JsonException("The saved Fighter migration baseline is invalid.", exception);
        }

        baseline.Validate();
        return baseline;
    }

    internal static JsonSerializerOptions StrictOptions(JsonSerializerOptions options)
    {
        return new()
        {
            PropertyNamingPolicy = options.PropertyNamingPolicy,
            PropertyNameCaseInsensitive = false,
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false
        };
    }
}
