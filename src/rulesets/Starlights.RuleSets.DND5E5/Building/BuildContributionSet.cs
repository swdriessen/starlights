using System.Globalization;
using Starlights.RuleSets.Core.Computation;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Declaration-derived scalar inputs; no historical HP or acceptance data.
internal sealed class BuildContributionSet
{
    internal Dictionary<string, List<CompiledStatisticContribution>> Contributions { get; } = new(StringComparer.Ordinal);
    internal IReadOnlyList<(string Path, ContentElement Element, string? Decision)> AbilityDefinitions { get; private init; } = [];
    internal IReadOnlyDictionary<string, int> AbilityLimits { get; private init; } = new Dictionary<string, int>();
    internal Dictionary<string, int> AbilityBaseScores { get; } = new(StringComparer.Ordinal);

    internal static BuildContributionSet Collect(BuildEvaluationIntent intent, ContentPack pack,
        IReadOnlyList<(string Path, ContentElement Element, string? Decision)> occurrences, string? inputIssue)
    {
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
            var baseScore = assigned ? input : ability.DefaultInput ?? 0;
            result.AbilityBaseScores.Add(ability.Prefix, baseScore);
            result.Add($"{ability.Prefix}.score", inputIssue is not null ? "invalid.input"
                : baseScore.ToString(CultureInfo.InvariantCulture),
                assigned ? $"{occurrence.Path}/input/{intent.AbilityGeneration.Method}"
                    : $"{occurrence.Path}/fallback/{(ability.DefaultInput.HasValue ? "declared-default" : "zero")}");
            result.Add($"{ability.Prefix}.modifier", ability.Modifier, $"{occurrence.Path}/modifier");
        }
        var wornArmor = ArmorEquipmentAuthority.Resolve(pack, intent.Receipts, intent.ArmorId);
        foreach (var occurrence in occurrences)
        {
            foreach (var rule in occurrence.Element.Rules.Where(rule => rule.Kind == "statistic"
                && (!rule.RequiresArmor || wornArmor is not null)))
            {
                result.Add(rule.Target!, rule.Value!, $"{occurrence.Path}/{rule.Id}");
            }
        }
        if (wornArmor is { } worn)
        {
            var armorBase = worn.Armor.ArmorClass.ToString(CultureInfo.InvariantCulture);
            var value = worn.Armor.AddDexterity && !intent.Inputs.ContainsKey("dexterity")
                && !definitions.Any(occurrence => occurrence.Element.Property<AbilityProperty>() is
                    { Prefix: "dexterity", DefaultInput: not null })
                    ? "invalid.input"
                    : worn.Armor.AddDexterity ? $"{armorBase} + dexterity.modifier" : armorBase;
            result.Add("armor-class", value,
                $"{worn.Item.Id}/armor");
        }
        else if (intent.ArmorId is null)
        {
            result.Add("armor-class", "10 + dexterity.modifier", "unarmored");
        }
        else
        {
            result.Add("armor-class", "invalid.input", $"{intent.ArmorId}/invalid-armor");
        }
        return result;
    }

    private void Add(string target, string value, string source)
    {
        Add(BuildViewRequestCache.GetOrCreateContribution(target, value, source, () =>
        {
            var expression = NumericExpression.Parse(value);
            return new CompiledStatisticContribution(target, source, NumericExpression.References(value),
                calculate => expression.Evaluate(reference => calculate(reference)));
        }));
    }

    internal void Add(CompiledStatisticContribution contribution)
    {
        if (!Contributions.TryGetValue(contribution.Output, out var values))
        {
            Contributions[contribution.Output] = values = [];
        }
        values.Add(contribution);
    }
}
