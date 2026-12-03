using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// Wire validation only: semantic level and gain checks must follow receipt lookup.
internal static class FighterLevelEditParser
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    internal static bool TryParse(ReadOnlySpan<byte> json, out FighterAdvancementEditRequest? request)
    {
        request = null;
        try
        {
            var parsed = JsonSerializer.Deserialize<FighterAdvancementEditRequest>(json, _options);
            if (parsed is null || parsed.ExpectedContent is null || parsed.NewGains is null
                || parsed.NewGains.Any(gain => gain is null))
            {
                return false;
            }

            request = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            // The binding constructor rejects invalid content identities and versions.
            return false;
        }
    }
}
