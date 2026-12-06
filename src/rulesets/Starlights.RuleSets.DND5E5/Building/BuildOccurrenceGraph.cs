using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Shared declaration traversal over non-HP intent. A class host is supplied separately
// by the validated complete or initial root/entry boundary.
internal sealed class BuildOccurrenceGraph(
    ContentPack pack, BuildEvaluationIntent intent, int? f05Version,
    FighterAdvancementFacts.ClassEntry? fighterEntry,
    FighterAdvancementLifecycle.FighterProgressionProjection? progression,
    IReadOnlySet<string>? disabledRules,
    Func<ContentElement, bool> repeatableTraining)
{
    internal List<(string Path, ContentElement Element, string? Decision)> Occurrences { get; } = [];
    internal List<(string Id, ContentElement Element, SelectionContentRule Rule, string OriginId)> Decisions { get; } = [];
    internal HashSet<string> Excluded { get; } = new(StringComparer.Ordinal);

    internal void Clear()
    {
        Occurrences.Clear();
        Decisions.Clear();
    }

    internal void Apply(string id, string path, int depth, string? decision = null)
    {
        if (Excluded.Contains(path))
        {
            return;
        }
        if (depth > 30 || Occurrences.Count > 500)
        {
            throw new InvalidOperationException("The content graph exceeds supported limits.");
        }
        var element = pack.Elements[id];
        var fighterPath = fighterEntry is null ? null : $"{fighterEntry.GrantOccurrence}/{fighterEntry.ClassElementId}";
        Occurrences.Add((path, element, decision));
        foreach (var declared in element.Rules)
        {
            if (f05Version == 2 && element.Id == "srd521:class:fighter"
                && declared.Id == "masteries" && declared.Kind == "selection"
                && (fighterEntry is null || path != fighterPath))
            {
                continue;
            }
            var rule = progression is not null && path == fighterPath && declared.Id == "masteries"
                && declared is SelectionContentRule mastery
                ? mastery with { Count = progression.WeaponMasteryChoices } : declared;
            var origin = progression is not null && path == fighterPath && rule.Id == "masteries"
                && rule.Kind == "selection"
                ? FighterChoiceIdentity.Selection(Guid.Parse(fighterEntry!.EntryId),
                    [fighterEntry.GrantOccurrence, fighterEntry.ClassElementId], rule.Id)
                : $"{path}/{rule.Id}";
            if (rule.Kind == "grant" && disabledRules?.Contains(origin) != true && InputRequirement(rule.Requirement))
            {
                Apply(rule.Target!, origin, depth + 1);
            }
            if (rule is SelectionContentRule selection)
            {
                Decisions.Add((origin, element, selection, path));
                if (intent.Choices.TryGetValue(origin, out var answers))
                {
                    foreach (var answer in (answers.Count <= selection.Count ? answers : [])
                        .Where(answer => pack.Elements.TryGetValue(answer, out var candidate) && ContentPack.Matches(rule, candidate)))
                    {
                        var answerPath = FighterChoiceIdentity.TryReadSelection(origin, out var classOrigin) && classOrigin is not null
                            ? FighterChoiceIdentity.Answer(classOrigin.EntryId, classOrigin.GrantPath, classOrigin.DecisionId, answer)
                            : $"{origin}/{answer}";
                        Apply(answer, answerPath, depth + 1, origin);
                    }
                }
            }
        }
        if (element.Property<FeatDefinitionProperty>() is { Prerequisite.Kind: "none", AbilityIncrease: null } feat
            && feat.Effects.All(effect => effect is FeatDefinitionProperty.ProficiencyChoice))
        {
            foreach (var effect in feat.Effects.OfType<FeatDefinitionProperty.ProficiencyChoice>())
            {
                var origin = ProficiencyChoiceIdentity(path, effect.Id);
                var ids = pack.Elements.Values.Where(candidate =>
                        effect.Types.Contains("skill", StringComparer.Ordinal) && candidate.Type == "skill"
                        || effect.Types.Contains("tool", StringComparer.Ordinal) && candidate.Property<ToolProficiencyProperty>() is not null)
                    .Select(candidate => candidate.Id).ToArray();
                var rule = new SelectionContentRule(effect.Id, null, Array.AsReadOnly(ids),
                    effect.Count) { IsProficiencyChoice = true };
                Decisions.Add((origin, element, rule, path));
                if (intent.Choices.TryGetValue(origin, out var answers))
                {
                    foreach (var answer in (answers.Count <= rule.Count ? answers : [])
                        .Where(answer => pack.Elements.TryGetValue(answer, out var candidate) && ContentPack.Matches(rule, candidate)))
                    {
                        Apply(answer, $"{origin}/{answer}", depth + 1, origin);
                    }
                }
            }
        }
    }

    internal void ExcludeDuplicateOccurrences()
    {
        foreach (var occurrence in Occurrences.Where(item => item.Decision is not null))
        {
            if (occurrence.Element.Property<ToolProficiencyProperty>() is null && !repeatableTraining(occurrence.Element)
                && Occurrences.Any(other => other.Element.Id == occurrence.Element.Id && other.Path != occurrence.Path
                    && !(f05Version == 2 && occurrence.Element.Type == "skill"
                        && (IsProficiencyChoice(occurrence.Path) || IsProficiencyChoice(other.Path)))))
            {
                Excluded.Add(occurrence.Path);
            }
        }
    }

    private bool InputRequirement(RequirementDeclaration? requirement)
    {
        return requirement is not AbilityInputRequirement ability
            || intent.Inputs.TryGetValue(ability.AbilityPrefix, out var input) && input >= ability.AtLeast;
    }

    private static bool IsProficiencyChoice(string path)
    {
        return path.StartsWith("dnd5e5-p1.", StringComparison.Ordinal);
    }

    internal static string ProficiencyChoiceIdentity(string path, string effect)
    {
        static string Encode(string value)
        {
            return Convert.ToBase64String(new System.Text.UTF8Encoding(false, true).GetBytes(value))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        return $"dnd5e5-p1.{Encode(path)}.{Encode(effect)}";
    }
}
