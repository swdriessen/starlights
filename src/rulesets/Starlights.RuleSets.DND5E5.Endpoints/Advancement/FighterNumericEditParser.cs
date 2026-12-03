using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Parses the numeric edit wire shape without deciding whether the edit is available.
/// </summary>
public static class FighterNumericEditParser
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

    /// <summary>
    /// Reads the complete request, rejecting malformed or null required wire members.
    /// Semantic validation belongs after the coordinator's receipt lookup.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> json, out FighterAbilityIncreaseEditRequest? request)
    {
        request = null;
        try
        {
            var parsed = JsonSerializer.Deserialize<FighterAbilityIncreaseEditRequest>(json, _options);
            if (parsed is null || parsed.ExpectedContent is null || parsed.SelectionId is null
                || parsed.FeatId is null || parsed.ChildDecisionId is null || parsed.Increases is null
                || parsed.Increases.Any(increase => increase is null || increase.AbilityId is null))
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
            // The existing content binding constructor rejects malformed identities and versions.
            return false;
        }
    }
}
