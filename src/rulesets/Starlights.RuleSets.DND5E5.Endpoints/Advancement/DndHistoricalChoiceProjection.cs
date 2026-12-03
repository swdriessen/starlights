using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// This view contains saved structural intent only, never qualified contributions.
internal static class DndHistoricalChoiceProjection
{
    internal static IReadOnlyList<DndHistoricalClassChoice> Project(CharacterEditState state, BuildRules rules,
        CharacterAdvancementCapabilityProvider provider, CharacterBuildResponse build, DndChoiceAnnotations annotations)
    {
        var composition = state.Character.Build!.Composition;
        var facts = BuildRules.Facts(composition).Advancement!;
        if (rules.Content.PackVersion != "1.0.0")
        {
            return [];
        }

        if (rules.Content.PackVersion != "1.0.0" || provider.Key.Content != rules.Content)
        {
            throw new CharacterCapabilityEditConflictException("character.saved-state-invalid");
        }

        var structural = provider.RevalidateHistoricalClassChoices(composition);
        if (structural.Count != facts.ClassChoices.Count)
        {
            throw new CharacterCapabilityEditConflictException("character.saved-state-invalid");
        }
        var genericSelections = build.Selections.Select(selection => selection.Id)
            .Concat(build.RetainedAnswers.Select(answer => answer.DecisionId)).ToHashSet(StringComparer.Ordinal);
        var genericOccurrences = annotations.RetainedAnswers.Where(answer => answer.AnswerOccurrenceId is not null)
            .Select(answer => answer.AnswerOccurrenceId!).ToHashSet(StringComparer.Ordinal);
        var selectionIds = new HashSet<string>(StringComparer.Ordinal);
        var occurrenceIds = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<DndHistoricalClassChoice>();
        for (var index = 0; index < structural.Count; index++)
        {
            var projection = structural[index];
            var choice = facts.ClassChoices[index];
            if (projection.Choice != choice || projection.State == FighterAdvancementLifecycle.ClassChoiceState.Invalid
                || !Guid.TryParseExact(choice.EntryId, "D", out var entry)
                || facts.Entries.Count(candidate => candidate.EntryId == choice.EntryId) != 1
                || choice.GrantPath.Count == 0 || choice.Answers.Count == 0
                || choice.Answers.Distinct(StringComparer.Ordinal).Count() != choice.Answers.Count)
            {
                throw new CharacterCapabilityEditConflictException("character.saved-state-invalid");
            }

            var selection = FighterChoiceIdentity.Selection(entry, choice.GrantPath, choice.DecisionId);
            if (!selectionIds.Add(selection) || genericSelections.Contains(selection))
            {
                throw new CharacterCapabilityEditConflictException("character.saved-state-invalid");
            }

            var (choiceState, reasons) = projection.State == FighterAdvancementLifecycle.ClassChoiceState.Dormant
                ? (DndHistoricalClassChoice.ChoiceState.Dormant, new[]
                {
                    Reason("decision.unavailable", "The granting class context is inactive.", selection)
                })
                : projection.Capacity is { ExcessCount: > 0 }
                    ? (DndHistoricalClassChoice.ChoiceState.Invalid, new[]
                    {
                        Reason("decision.excess", "The saved answers exceed the declared capacity.", selection)
                    })
                    : (DndHistoricalClassChoice.ChoiceState.Unresolved, projection.Capacity is null
                        ? new[]
                        {
                            Reason("decision.qualification-unavailable", "The historical answer cannot be verified or applied.", selection),
                            Reason("decision.capacity-unavailable", "The pinned decision capacity cannot be established.", selection)
                        }
                        : new[]
                        {
                            Reason("decision.qualification-unavailable", "The historical answer cannot be verified or applied.", selection)
                        });
            var answers = choice.Answers.Select(answer =>
            {
                var name = rules.Element(answer).Name;
                var occurrence = FighterChoiceIdentity.Answer(entry, choice.GrantPath, choice.DecisionId, answer);
                if (string.IsNullOrWhiteSpace(answer) || string.IsNullOrWhiteSpace(name)
                    || !occurrenceIds.Add(occurrence) || genericOccurrences.Contains(occurrence))
                {
                    throw new CharacterCapabilityEditConflictException("character.saved-state-invalid");
                }
                return new DndHistoricalClassChoice.Answer(answer, name, occurrence);
            }).ToArray();
            result.Add(new(selection, new(entry, choice.GrantPath, choice.DecisionId), choiceState,
                Array.AsReadOnly(reasons), Array.AsReadOnly(answers)));
        }
        return Array.AsReadOnly(result.ToArray());
    }

    private static CharacterReasonResponse Reason(string code, string message, string selectionId)
    {
        return new(code, message, new("selection", selectionId, null), []);
    }
}
