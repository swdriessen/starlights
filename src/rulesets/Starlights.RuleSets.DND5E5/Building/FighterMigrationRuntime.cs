using System.Security.Cryptography;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// In-memory runtime only. The persisted codec/upcast guards remain closed.
internal static class FighterMigrationRuntime
{
    private const string _rootSelection = "srd521:character:default/class";
    private const string _fighter = "srd521:class:fighter";

    internal static void ValidateBefore(BuildRules rules, ICharacterComposition composition,
        CharacterAdvancementCapabilityProvider provider)
    {
        var facts = BuildRules.Facts(composition);
        var advancement = facts.Advancement!;
        var view = rules.View(composition);
        if (advancement.Entries[0].Active != ActiveFighter(view)
            || advancement.MigrationBaseline!.Status == FighterMigrationBaselineStatus.Pending
                && EligibleConstitution(facts, view) is not null
                && provider.CurrentConstitutionModifier(rules, composition) is not null)
        {
            throw new InvalidSavedBuildCompositionException(
                "The migrated Fighter context or first eligible baseline resolution is invalid.");
        }
    }

    internal static BuildFacts Reconcile(BuildRules rules, BuildFacts facts, EditAcceptanceCandidate acceptance,
        CharacterAdvancementCapabilityProvider provider)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        var advancement = facts.Advancement!;
        var active = ActiveFighter(rules.View(Compose(facts)));
        advancement = advancement.With(entries: [advancement.Entries[0] with { Active = active }]);
        var updated = Copy(facts, advancement);
        var view = rules.View(Compose(updated));
        if (advancement.MigrationBaseline!.Status == FighterMigrationBaselineStatus.Pending
            && EligibleConstitution(updated, view) is { } constitution
            && provider.CurrentConstitutionModifier(rules, Compose(updated)) == constitution.Modifier)
        {
            // Bind only the validated actual input and independently evaluated active
            // context, never a fallback or a fabricated historical gain.
            var context = new
            {
                Content = rules.Content,
                Facts = CanonicalFacts(updated),
                Advancement = FighterMigratedFactsJson.Write(advancement, new JsonSerializerOptions())
            };
            var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(context)));
            advancement = advancement.ResolveMigrationBaseline(new(
                acceptance.OperationId, acceptance.AcceptedRevision, constitution.Input!.Value,
                constitution.Score!.Value, constitution.Modifier!.Value, checked(10 + constitution.Modifier.Value),
                hash, constitution.Sources, view.Sources.Where(source => source.Selected)
                    .Select(source => source.Id).Order(StringComparer.Ordinal).ToArray()), acceptance);
            updated = Copy(facts, advancement);
        }
        return updated;
    }

    private static AbilityResult? EligibleConstitution(BuildFacts facts, BuildView view)
    {
        if (!facts.Advancement!.Entries[0].Active || !ActiveFighter(view))
        {
            return null;
        }
        var constitution = view.Abilities.SingleOrDefault(ability => ability.Id == "constitution");
        return constitution is { IsFallback: false, Input: not null, Score: not null,
            Modifier: not null, Issue: null, CalculationIssues.Count: 0 } ? constitution : null;
    }

    private static bool ActiveFighter(BuildView view)
    {
        return view.Selections.SingleOrDefault(selection => selection.Id == _rootSelection)
            ?.AnswerStatuses.Any(answer => answer.AnswerId == _fighter && answer.State == AnswerState.Active) == true;
    }

    private static BuildFacts Copy(BuildFacts facts, FighterAdvancementFacts advancement)
    {
        return new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement, facts.WieldIntents);
    }

    private static BuildFacts CanonicalFacts(BuildFacts facts)
    {
        return new(facts.Choices.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value),
            facts.Inputs.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value),
            facts.Receipts, facts.ArmorId, facts.WeaponId, facts.AbilityGeneration,
            facts.OptionOverrides.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value),
            facts.SourceIds, null, facts.WieldIntents);
    }

    private static CharacterComposition Compose(BuildFacts facts)
    {
        return new(new("awaiting-choices"), facts);
    }
}
