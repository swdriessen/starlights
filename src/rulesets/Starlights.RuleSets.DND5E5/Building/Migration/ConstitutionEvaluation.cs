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
        var input = ConstitutionInputEvaluation.Evaluate(intent.Inputs, view, unresolvedClassDependencies);
        var determined = input.State == "valid" && input is { Score: >= 3 and <= 30, Modifier: >= -5 and <= 10 }
            && input.Modifier == (int)Math.Floor((input.Score.Value - 10) / 2.0);
        return new(root.Entry.EntryId, root.Entry.GrantOccurrence, root.Occurrence, root.Active, root.Entry.ClassLevel,
            CharacterClassLevelContext.Resolve(root)?.CharacterLevel,
            Array.AsReadOnly(root.Qualification.Reasons.Select(reason => reason.Code).ToArray()),
            Array.AsReadOnly(intent.SourceIds.ToArray()), input.State, input.RawInput, input.IsFallback, input.Issue,
            determined ? "determined" : "indeterminate", determined ? input.Score : null,
            determined ? input.Modifier : null, input.Sources, input.Dependencies);
    }

    internal bool SameEvaluation(ConstitutionEvaluation other)
    {
        return EntryId == other.EntryId && RootSelectionId == other.RootSelectionId && RootOccurrence == other.RootOccurrence
            && RootActive == other.RootActive && RetainedClassLevel == other.RetainedClassLevel && CharacterLevel == other.CharacterLevel
            && RootReasonCodes.SequenceEqual(other.RootReasonCodes, StringComparer.Ordinal)
            && SelectedSourceIds.SequenceEqual(other.SelectedSourceIds, StringComparer.Ordinal)
            && InputState == other.InputState && RawInput == other.RawInput && IsFallback == other.IsFallback
            && InputIssue == other.InputIssue && EffectiveState == other.EffectiveState && Score == other.Score && Modifier == other.Modifier
            && ContributingSources.SequenceEqual(other.ContributingSources, StringComparer.Ordinal)
            && UnresolvedDependencies.SequenceEqual(other.UnresolvedDependencies);
    }
}
