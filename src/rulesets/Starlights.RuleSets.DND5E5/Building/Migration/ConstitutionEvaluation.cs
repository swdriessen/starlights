using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal sealed record ConstitutionEvaluation(
    string EntryId, string RootSelectionId, string RootOccurrence, bool RootActive,
    int RetainedClassLevel, int? CharacterLevel, IReadOnlyList<string> RootReasonCodes,
    IReadOnlyList<string> SelectedSourceIds, string InputState, int? RawInput, bool IsFallback,
    string? InputIssue, string EffectiveState, int? Score, int? Modifier,
    IReadOnlyList<string> ContributingSources, IReadOnlyList<DiagnosticSubject> UnresolvedDependencies)
{
    internal bool Eligible => RootActive && CharacterLevel == 1 && InputState == "valid"
        && !IsFallback && EffectiveState == "determined" && UnresolvedDependencies.Count == 0;

    internal static ConstitutionEvaluation FromView(ValidatedFighterRootContext root, BuildEvaluationIntent intent,
        BuildView view, IReadOnlyList<DiagnosticSubject> unresolvedClassDependencies)
    {
        var ability = view.Abilities.SingleOrDefault(item => item.Id == "constitution");
        var raw = intent.Inputs.TryGetValue("constitution", out var input) ? input : (int?)null;
        var dependencies = (ability?.CalculationIssues.SelectMany(issue => issue.Dependencies) ?? [])
            .Concat(unresolvedClassDependencies).Distinct().ToArray();
        var fallback = ability?.IsFallback ?? true;
        var state = raw is null ? "absent" : ability?.Issue is not null ? "invalid"
            : ability is null || fallback || ability.CalculationIssues.Count > 0 || dependencies.Length > 0
                ? "indeterminate" : "valid";
        var determined = state == "valid" && ability is { Score: >= 3 and <= 30, Modifier: >= -5 and <= 10 }
            && ability.Modifier == (int)Math.Floor((ability.Score.Value - 10) / 2.0);
        return new(root.Entry.EntryId, root.Entry.GrantOccurrence, root.Occurrence, root.Active, root.Entry.ClassLevel,
            CharacterClassLevelContext.Resolve(root)?.CharacterLevel,
            Array.AsReadOnly(root.Qualification.Reasons.Select(reason => reason.Code).ToArray()),
            Array.AsReadOnly(intent.SourceIds.ToArray()), state, raw, fallback, ability?.Issue,
            determined ? "determined" : "indeterminate", determined ? ability!.Score : null,
            determined ? ability!.Modifier : null, Array.AsReadOnly(ability?.Sources.ToArray() ?? []),
            Array.AsReadOnly(dependencies));
    }
}
