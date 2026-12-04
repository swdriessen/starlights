using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// Takes the same owner-read state and Ruleset evaluation as the enclosing projection.
// The caller must validate the exact provider/pin before projection.
internal static class DndAdvancementProjection
{
    internal static DndAdvancementResponse Project(
        CharacterEditState state, BuildRules rules, BuildView view,
        CharacterAdvancementCapabilityProvider provider)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Advancement.DND5E5.ProjectProgression");
        var build = state.Character.Build
            ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        if (build.RulesetId != provider.Key.RulesetId || build.Content != provider.Key.Content
            || rules.RulesetId != build.RulesetId || rules.Content != build.Content)
        {
            throw new CharacterCapabilityEditConflictException("character.content-unavailable");
        }

        var composition = build.Composition;
        var buildFacts = BuildRules.Facts(composition);
        DndCurrentSnapshotGuard.Validate(state, buildFacts, view);
        var facts = buildFacts.Advancement
            ?? throw new InvalidOperationException("F05 advancement facts are unavailable.");
        var entries = facts.Entries.OrderBy(entry => entry.Order).ToArray();
        var current = view.Abilities.SingleOrDefault(ability => ability.Id == "constitution");
        // A dormant retained answer cannot contribute. Live unverified numeric intent must
        // not cause the independently evaluated baseline to be mislabeled as current.
        var modifier = state.Status == "ready"
            && !provider.HasUnresolvedConstitutionDependencies(composition)
            && current is { IsFallback: false, Issue: null, Modifier: not null, CalculationIssues.Count: 0 }
                ? current.Modifier : null;
        var hitPoints = provider.ProjectHitPoints(composition, modifier);
        var order = entries.ToDictionary(entry => entry.EntryId, entry => entry.Order, StringComparer.Ordinal);
        var gains = hitPoints.Gains.OrderBy(gain => order[gain.Gain.EntryId])
            .ThenBy(gain => gain.Gain.ClassLevel).Select(gain =>
            {
                var active = gain.IsActive;
                var availableModifier = active ? modifier : null;
                var issues = active && state.Status != "ready"
                    ? new[] { Issue("operation." + state.Status, "The current Character calculation is not ready.", gain.Gain.GainId) }
                    : active && gain.Gain.State == FighterAdvancementFacts.HitPointGainState.Pending
                    ? new[] { Issue("gain.pending", "The gain is awaiting a resolved Constitution modifier.", gain.Gain.GainId) }
                    : active && availableModifier is null
                        ? new[] { Issue("constitution-unresolved", "The current Constitution modifier is unavailable.", gain.Gain.GainId) }
                        : Array.Empty<CharacterReasonResponse>();
                return new DndAdvancementResponse.Gain(Guid.Parse(gain.Gain.GainId), Guid.Parse(gain.Gain.EntryId),
                    gain.Gain.ClassLevel, gain.Gain.Role, gain.Gain.Method, gain.Gain.RawInput, gain.Gain.State,
                    active ? DndAdvancementResponse.GainActivity.Active : DndAdvancementResponse.GainActivity.Dormant,
                    gain.Gain.ConstitutionModifierAtGain, gain.Gain.AcceptedBase,
                    availableModifier, gain.CurrentConstitutionAdjustment, gain.CurrentContribution, issues);
            }).ToArray();
        return new(DndAdvancementResponse.AdvancementStatus.Supported,
            provider.Key.CapabilityId, provider.Key.ContractVersion, [],
            rules.Content.PackVersion == "1.3.0"
                ? rules.CharacterLevel(buildFacts, view)
                : entries.Any(entry => entry.Active) ? hitPoints.CharacterLevel : null,
            Array.AsReadOnly(entries.Select(entry => new DndAdvancementResponse.Entry(
                Guid.Parse(entry.EntryId), entry.ClassElementId, rules.Element(entry.ClassElementId).Name,
                entry.Order, entry.ClassLevel, entry.Active, entry.Order == 0)).ToArray()),
            Array.AsReadOnly(gains));
    }

    private static CharacterReasonResponse Issue(string code, string message, string gainId)
    {
        return new(code, message, new("gain", gainId, null), []);
    }
}
