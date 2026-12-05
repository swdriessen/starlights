using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class FighterMigratedFactsJson
{
    internal static JsonElement Write(FighterAdvancementFacts facts, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(facts);
        facts.ValidateStructure();
        if (facts.Version != 5 || facts.MigrationBaseline is null)
        {
            throw new InvalidSavedBuildCompositionException("The Fighter migration facts are invalid.");
        }

        var saved = new SavedFacts(facts.Version, facts.Entries, facts.ClassChoices, facts.HitPointGains,
            facts.AbilityIncreases!, FighterMigrationBaselineJson.Write(facts.MigrationBaseline, options));
        return JsonSerializer.SerializeToElement(saved, FighterMigrationBaselineJson.StrictOptions(options));
    }

    internal static FighterAdvancementFacts Read(JsonElement element, JsonSerializerOptions options)
    {
        var saved = element.Deserialize<SavedFacts>(FighterMigrationBaselineJson.StrictOptions(options))
            ?? throw new JsonException("The saved Fighter migration facts cannot be null.");
        if (saved.Version != 5)
        {
            throw new JsonException("The saved Fighter migration facts have an unsupported version.");
        }

        var baseline = FighterMigrationBaselineJson.Read(saved.MigrationBaseline, options);
        return FighterAdvancementFacts.CreateMigrated(saved.Entries, saved.ClassChoices, saved.HitPointGains,
            saved.AbilityIncreases, baseline);
    }

    private sealed record SavedFacts(
        int Version,
        IReadOnlyList<FighterAdvancementFacts.ClassEntry> Entries,
        IReadOnlyList<FighterAdvancementFacts.ClassChoice> ClassChoices,
        IReadOnlyList<FighterAdvancementFacts.HitPointGain> HitPointGains,
        IReadOnlyList<FighterAdvancementFacts.AbilityIncreaseDecision> AbilityIncreases,
        JsonElement MigrationBaseline);
}
