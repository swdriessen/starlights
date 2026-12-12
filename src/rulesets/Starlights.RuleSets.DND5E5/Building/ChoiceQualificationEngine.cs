using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Shared occurrence/answer fixed-point solver. Callbacks supply actual calculated
// snapshots and qualification, not preapproved answers or a serialized shadow build.
internal static class ChoiceQualificationEngine
{
    internal readonly record struct AnswerIdentity(string DecisionId, string AnswerId);
    internal sealed record Run(IReadOnlyDictionary<string, IReadOnlyList<string>> Choices,
        IReadOnlySet<AnswerIdentity> Cycles);

    internal static Run Resolve(
        IReadOnlyDictionary<string, IReadOnlyList<string>> recorded,
        Func<IReadOnlyDictionary<string, IReadOnlyList<string>>, IReadOnlySet<AnswerIdentity>, Run> solve,
        Action<long>? reportResolution = null)
    {
        var cycles = new HashSet<AnswerIdentity>();
        var empty = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var active = recorded;
        var count = recorded.Values.Sum(answers => (long)answers.Count);
        for (var resolution = 0L; resolution <= count; resolution++)
        {
            reportResolution?.Invoke(resolution + 1);
            var fromRecorded = solve(recorded, cycles);
            var fromIndependent = solve(empty, cycles);
            var difference = Identities(fromRecorded.Choices);
            difference.SymmetricExceptWith(Identities(fromIndependent.Choices));
            var newCycles = fromRecorded.Cycles.Concat(fromIndependent.Cycles).Concat(difference)
                .Where(answer => !cycles.Contains(answer)).ToHashSet();
            if (newCycles.Count == 0)
            {
                active = fromRecorded.Choices;
                break;
            }
            cycles.UnionWith(newCycles);
            active = WithoutAnswers(fromRecorded.Choices, cycles);
        }
        return new(WithoutAnswers(active, cycles), cycles);
    }

    internal static Run Solve(
        IReadOnlyDictionary<string, IReadOnlyList<string>> recorded,
        IReadOnlyDictionary<string, IReadOnlyList<string>> initial,
        IReadOnlySet<AnswerIdentity> excluded,
        Func<IReadOnlyDictionary<string, IReadOnlyList<string>>, BuildView> evaluate,
        Func<Selection, BuildView, IReadOnlyDictionary<string, IReadOnlyList<string>>, EligibilityResult> qualifyRule,
        Func<ContentElement, Selection, BuildView, IReadOnlyDictionary<string, IReadOnlyList<string>>,
            EligibilityResult, EligibilityResult> qualifyAnswer,
        Func<ContentElement, bool> implemented,
        Func<string, ContentElement?> resolveCandidate)
    {
        var choices = WithoutAnswers(initial, excluded);
        var answerCount = recorded.Values.Sum(answers => (long)answers.Count);
        var history = new List<IReadOnlyDictionary<string, IReadOnlyList<string>>>();
        for (var pass = 0L; pass <= answerCount; pass++)
        {
            history.Add(choices);
            var evaluation = evaluate(choices);
            var next = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var selection in evaluation.Selections)
            {
                var answers = recorded.GetValueOrDefault(selection.Id) ?? [];
                if (answers.Count == 0 || selection.Count is null || answers.Count > selection.Count)
                {
                    continue;
                }
                var decisionChoices = choices.ContainsKey(selection.Id)
                    ? RemoveDecision(choices, selection.Id) : choices;
                var decisionView = ReferenceEquals(decisionChoices, choices) ? evaluation : evaluate(decisionChoices);
                var rule = qualifyRule(selection, decisionView, decisionChoices);
                if (rule.State != EligibilityState.Eligible)
                {
                    continue;
                }
                var accepted = new List<string>();
                foreach (var id in answers)
                {
                    if (excluded.Contains(new(selection.Id, id)))
                    {
                        continue;
                    }
                    // The selection declaration, not the current selectable subset, establishes domain.
                    // Snapshot.Options omits already-applied candidates; resolve from actual pack.
                    var candidate = resolveCandidate(id);
                    if (candidate is null || !ContentPack.Matches(selection.SelectionRule!, candidate)
                        || accepted.Contains(id, StringComparer.Ordinal))
                    {
                        continue;
                    }
                    var previewChoices = choices;
                    var preview = evaluation;
                    if (choices.TryGetValue(selection.Id, out var active) && active.Contains(id, StringComparer.Ordinal))
                    {
                        previewChoices = active.Count == 1 ? decisionChoices : RemoveAnswer(choices, selection.Id, id);
                        preview = active.Count == 1 ? decisionView : evaluate(previewChoices);
                    }
                    if (qualifyAnswer(candidate, selection, preview, previewChoices, rule).State == EligibilityState.Eligible
                        && implemented(candidate))
                    {
                        accepted.Add(id);
                    }
                }
                if (accepted.Count > 0)
                {
                    next[selection.Id] = Array.AsReadOnly(accepted.ToArray());
                }
            }
            if (Equal(choices, next))
            {
                return new(next, new HashSet<AnswerIdentity>());
            }
            var repeated = history.FindIndex(previous => Equal(previous, next));
            if (repeated >= 0)
            {
                return new(next, ChangingAnswers(history.Skip(repeated).Append(next)));
            }
            choices = next;
        }
        return new(choices, ChangingAnswers(history.Append(choices)));

    }

    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> WithoutAnswers(
        IReadOnlyDictionary<string, IReadOnlyList<string>> choices, IReadOnlySet<AnswerIdentity> excluded)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (key, answers) in choices)
        {
            var retained = answers.Where(answer => !excluded.Contains(new(key, answer))).ToArray();
            if (retained.Length > 0)
            {
                result[key] = Array.AsReadOnly(retained);
            }
        }
        return result;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> RemoveDecision(
        IReadOnlyDictionary<string, IReadOnlyList<string>> choices, string id)
    {
        return choices.Where(pair => pair.Key != id).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> RemoveAnswer(
        IReadOnlyDictionary<string, IReadOnlyList<string>> choices, string decision, string answer)
    {
        var result = choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var index = Array.IndexOf(choices[decision].ToArray(), answer);
        result[decision] = Array.AsReadOnly(choices[decision].Where((_, position) => position != index).ToArray());
        return result;
    }

    private static bool Equal(IReadOnlyDictionary<string, IReadOnlyList<string>> left,
        IReadOnlyDictionary<string, IReadOnlyList<string>> right)
    {
        return left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var answers)
            && pair.Value.SequenceEqual(answers, StringComparer.Ordinal));
    }

    private static HashSet<AnswerIdentity> ChangingAnswers(
        IEnumerable<IReadOnlyDictionary<string, IReadOnlyList<string>>> states)
    {
        var identities = states.Select(state => state.SelectMany(pair =>
            pair.Value.Select(answer => new AnswerIdentity(pair.Key, answer))).ToHashSet()).ToArray();
        return identities.SelectMany(state => state).Distinct()
            .Where(answer => identities.Any(state => state.Contains(answer))
                && identities.Any(state => !state.Contains(answer))).ToHashSet();
    }

    private static HashSet<AnswerIdentity> Identities(IReadOnlyDictionary<string, IReadOnlyList<string>> choices)
    {
        return choices.SelectMany(pair => pair.Value.Select(answer => new AnswerIdentity(pair.Key, answer))).ToHashSet();
    }
}
