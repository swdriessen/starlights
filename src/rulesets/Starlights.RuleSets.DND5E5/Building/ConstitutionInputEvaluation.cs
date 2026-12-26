using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

internal sealed record ConstitutionInputEvaluation(string State, int? RawInput, bool IsFallback,
    string? Issue, int? Score, int? Modifier, IReadOnlyList<string> Sources,
    IReadOnlyList<DiagnosticSubject> Dependencies)
{
    internal static ConstitutionInputEvaluation Evaluate(IReadOnlyDictionary<string, int> inputs, BuildView view,
        IReadOnlyList<DiagnosticSubject> classDependencies)
    {
        var ability = view.Abilities.SingleOrDefault(item => item.Id == "constitution");
        var raw = inputs.TryGetValue("constitution", out var input) ? input : (int?)null;
        var dependencies = (ability?.CalculationIssues.SelectMany(issue => issue.Dependencies) ?? [])
            .Concat(classDependencies).Distinct().ToArray();
        var fallback = ability?.IsFallback ?? true;
        var state = raw is null ? "absent" : ability?.Issue is not null ? "invalid"
            : ability is null || fallback || ability.CalculationIssues.Count > 0 || dependencies.Length > 0
                ? "indeterminate" : "valid";
        return new(state, raw, fallback, ability?.Issue, ability?.Score, ability?.Modifier,
            Array.AsReadOnly(ability?.Sources.ToArray() ?? []), Array.AsReadOnly(dependencies));
    }
}
