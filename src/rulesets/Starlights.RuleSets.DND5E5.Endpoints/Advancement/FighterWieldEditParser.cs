using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Strictly reads DND wield edit wire shapes without deciding eligibility.</summary>
public static class FighterWieldEditParser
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

    /// <summary>Parses an atomic role and hand edit.</summary>
    public static bool TryParse(ReadOnlySpan<byte> json, out FighterWieldEditRequest? request)
    {
        request = null;
        try
        {
            var value = JsonSerializer.Deserialize<FighterWieldEditRequest>(json, _options);
            if (value is null || value.ExpectedContent is null || value.HandIds?.Any(hand => hand is null) == true)
            {
                return false;
            }
            request = value;
            return true;
        }
        catch (JsonException) { return false; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>Parses an explicit retained-intent removal.</summary>
    public static bool TryParseClear(ReadOnlySpan<byte> json, out FighterClearWieldEditRequest? request)
    {
        request = null;
        try
        {
            var value = JsonSerializer.Deserialize<FighterClearWieldEditRequest>(json, _options);
            if (value is null || value.ExpectedContent is null || value.OwnedItemId is null)
            {
                return false;
            }
            request = value;
            return true;
        }
        catch (JsonException) { return false; }
        catch (ArgumentException) { return false; }
    }
}
