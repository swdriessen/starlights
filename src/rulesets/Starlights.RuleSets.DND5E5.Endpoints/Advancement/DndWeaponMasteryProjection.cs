using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// Inputs belong to the same authorized snapshot used for the weapon calculation.
internal static class DndWeaponMasteryProjection
{
    internal static DndWeaponMasteryResult Project(BuildRules rules, BuildFacts facts, BuildView view,
        string weaponId, WeaponProfileProperty profile)
    {
        var retained = view.RetainedAnswers.Where(answer =>
            rules.Element(answer.AnswerId).Property<WeaponMasteryProperty>()?.WeaponId == weaponId).ToArray();
        var saved = facts.Advancement!.ClassChoices.SelectMany(choice => choice.Answers
            .Where(answer => rules.Element(answer).Property<WeaponMasteryProperty>()?.WeaponId == weaponId)
            .Select(answer => new DndWeaponMasterySource(
                FighterChoiceIdentity.Selection(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId),
                answer, FighterChoiceIdentity.Answer(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId, answer))))
            .ToArray();
        var sources = retained.Where(answer => FighterChoiceIdentity.TryReadSelection(answer.DecisionId, out _))
            .Select(answer =>
            {
                _ = FighterChoiceIdentity.TryReadSelection(answer.DecisionId, out var origin);
                return new DndWeaponMasterySource(answer.DecisionId, answer.AnswerId,
                    FighterChoiceIdentity.Answer(origin!.EntryId, origin.GrantPath, origin.DecisionId, answer.AnswerId));
            }).ToArray();
        if (retained.Length == 0 && saved.Length == 0)
        {
            return new(DndWeaponMasteryState.Absent, null, [], []);
        }

        DndWeaponMasteryResult Unavailable(string code, string message, DndWeaponMasteryState state = DndWeaponMasteryState.Unavailable)
            => new(state, null, sources,
                [new(code, message, new("element", weaponId, null), [])]);

        if (retained.Length != 1 || saved.Length != 1 || sources.Length != 1 || sources[0] != saved[0]
            || retained[0].State != AnswerState.Active
            || !FighterChoiceIdentity.TryReadSelection(sources[0].SelectionId, out var origin) || origin is null)
        {
            return Unavailable("mastery.answer-unavailable", "A unique active mastery answer cannot be established.");
        }

        var entries = facts.Advancement.Entries.Where(entry => entry.Active).ToArray();
        var selection = view.Selections.SingleOrDefault(item => item.Id == sources[0].SelectionId);
        var parents = facts.Advancement.ClassChoices.Where(choice => choice.EntryId == origin.EntryId.ToString("D")
            && choice.DecisionId == origin.DecisionId
            && choice.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal)).ToArray();
        var capacity = entries.Length == 1
            ? rules.Element(entries[0].ClassElementId).Property<FighterAdvancementProperty>()?.ClassLevels
                .SingleOrDefault(level => level.Level == entries[0].ClassLevel)?.WeaponMasteryChoices
            : null;
        if (entries.Length != 1 || entries[0].EntryId != origin.EntryId.ToString("D")
            || entries[0].ClassElementId != "srd521:class:fighter" || origin.DecisionId != "masteries"
            || !origin.GrantPath.SequenceEqual([entries[0].GrantOccurrence, entries[0].ClassElementId], StringComparer.Ordinal)
            || entries[0].GrantOccurrence != $"{rules.Content.CharacterElementId}/class"
            || selection is null || selection.OriginId != $"{entries[0].GrantOccurrence}/{entries[0].ClassElementId}"
            || parents.Length != 1 || capacity is null || selection.Count != capacity || parents[0].Answers.Count > capacity
            || !selection.Answers.SequenceEqual(parents[0].Answers, StringComparer.Ordinal) || selection.ExcessCount > 0
            || selection.AnswerStatuses.Count(answer => answer.AnswerId == sources[0].AnswerId && answer.State == AnswerState.Active) != 1
            || !view.Occurrences.Any(item => item.Path == sources[0].AnswerOccurrenceId
                && item.Element.Id == sources[0].AnswerId)
            || rules.Element(weaponId).Property<WeaponProfileProperty>() != profile)
        {
            return Unavailable("mastery.source-inconsistent", "The mastery source does not match the current pinned weapon and class decision.");
        }

        if (!Enum.TryParse<DndWeaponMasteryKind>(profile.Mastery, out var effect)
            || !Enum.IsDefined(effect) || effect.ToString() != profile.Mastery)
        {
            return Unavailable("mastery.unsupported", "The selected mastery cannot be represented.", DndWeaponMasteryState.Unsupported);
        }

        return new(DndWeaponMasteryState.Resolved, effect, sources, []);
    }
}
