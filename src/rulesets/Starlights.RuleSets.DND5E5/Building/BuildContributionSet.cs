using System.Globalization;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Declaration-derived scalar inputs; no historical HP or acceptance data.
internal sealed class BuildContributionSet
{
    internal Dictionary<string, List<(string Value, string Source)>> Contributions { get; } = new(StringComparer.Ordinal);
    internal IReadOnlyList<(string Path, ContentElement Element, string? Decision)> AbilityDefinitions { get; private init; } = [];
    internal IReadOnlyDictionary<string, int> AbilityLimits { get; private init; } = new Dictionary<string, int>();

    internal static BuildContributionSet Collect(BuildEvaluationIntent intent, ContentPack pack,
        IReadOnlyList<(string Path, ContentElement Element, string? Decision)> occurrences,
        int? f05Version, FighterAdvancementLifecycle.FighterProgressionProjection? progression,
        FighterAdvancementFacts.ClassEntry? fighterEntry, string? inputIssue)
    {
        var fighterPath = fighterEntry is null ? null : $"{fighterEntry.GrantOccurrence}/{fighterEntry.ClassElementId}";
        var definitions = occurrences.Where(occurrence => occurrence.Element.Property<AbilityProperty>() is not null).ToArray();
        var result = new BuildContributionSet
        {
            AbilityDefinitions = Array.AsReadOnly(definitions),
            AbilityLimits = definitions.ToDictionary(occurrence => occurrence.Element.Property<AbilityProperty>()!.Prefix + ".score",
                occurrence => occurrence.Element.Property<AbilityProperty>()!.Maximum, StringComparer.Ordinal)
        };
        foreach (var occurrence in definitions)
        {
            var ability = occurrence.Element.Property<AbilityProperty>()!;
            var assigned = intent.Inputs.TryGetValue(ability.Prefix, out var input);
            result.Add($"{ability.Prefix}.score", inputIssue is not null ? "invalid.input"
                : (assigned ? input : ability.DefaultInput ?? 0).ToString(CultureInfo.InvariantCulture),
                assigned ? $"{occurrence.Path}/input/{intent.AbilityGeneration.Method}"
                    : $"{occurrence.Path}/fallback/{(ability.DefaultInput.HasValue ? "declared-default" : "zero")}");
            result.Add($"{ability.Prefix}.modifier", ability.Modifier, $"{occurrence.Path}/modifier");
        }
        var appliedSkills = new HashSet<(string ElementId, string RuleId)>();
        foreach (var occurrence in occurrences)
        {
            foreach (var rule in occurrence.Element.Rules.Where(rule => rule.Kind == "statistic"
                && (!rule.RequiresArmor || intent.ArmorId is not null)))
            {
                var duplicate = f05Version == 2 && occurrence.Element.Type == "skill"
                    && !appliedSkills.Add((occurrence.Element.Id, rule.Id));
                var value = rule.Value!;
                if (progression is not null && occurrence.Path == fighterPath)
                {
                    if (rule.Id == "level")
                    {
                        value = progression.ClassLevel.ToString(CultureInfo.InvariantCulture);
                    }
                    else if (rule.Id == "proficiency")
                    {
                        value = (2 + (progression.ClassLevel - 1) / 4).ToString(CultureInfo.InvariantCulture);
                    }
                }
                else if (progression is not null && occurrence.Path == $"{fighterPath}/second-wind" && rule.Id == "uses")
                {
                    value = progression.SecondWindUses.ToString(CultureInfo.InvariantCulture);
                }
                result.Add(rule.Target!, duplicate ? "0" : value, $"{occurrence.Path}/{rule.Id}");
            }
        }
        if (pack.Version is "1.2.0" or "1.3.0" && progression is not null && fighterEntry is not null
            && occurrences.Any(occurrence => occurrence.Path == fighterPath && occurrence.Element.Id == fighterEntry.ClassElementId))
        {
            var levels = pack.Elements[fighterEntry.ClassElementId].Property<FighterAdvancementProperty>()!.ClassLevels
                .Where(level => level.Level <= progression.ClassLevel).ToArray();
            void AddCount(string statistic, string field, Func<FighterAdvancementProperty.FighterClassLevelDeclaration, int?> select)
            {
                var declaration = levels.LastOrDefault(level => select(level).HasValue);
                if (declaration is not null)
                {
                    result.Add(statistic, select(declaration)!.Value.ToString(CultureInfo.InvariantCulture),
                        $"{fighterPath}/progression/{progression.EntryId}/class-level:{declaration.Level}/{field}");
                }
            }
            AddCount("fighter-attack-action-on-own-turn-attacks", "extraAttackCount", level => level.ExtraAttackCount);
            AddCount("fighter-action-surge-uses", "actionSurgeUses", level => level.ActionSurgeUses);
            AddCount("fighter-indomitable-uses", "indomitableUses", level => level.IndomitableUses);
        }
        var armor = intent.Receipts.SelectMany(receipt => receipt.Items).SingleOrDefault(item => item.Id == intent.ArmorId);
        if (armor is not null)
        {
            result.Add("armor-class", pack.Elements[armor.ElementId].Property<ArmorProperty>()!.ArmorClass
                .ToString(CultureInfo.InvariantCulture), $"{armor.Id}/armor");
        }
        else
        {
            result.Add("armor-class", "10 + dexterity.modifier", "unarmored");
        }
        return result;
    }

    private void Add(string target, string value, string source)
    {
        if (!Contributions.TryGetValue(target, out var values))
        {
            Contributions[target] = values = [];
        }
        values.Add((value, source));
    }
}
