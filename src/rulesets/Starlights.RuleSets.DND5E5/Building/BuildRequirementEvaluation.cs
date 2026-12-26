using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class BuildRequirementEvaluation
{
    internal static EligibilityResult Evaluate(RequirementDeclaration? requirement, BuildView view,
        IReadOnlyDictionary<string, int> inputs, DiagnosticSubject subject)
    {
        switch (requirement)
        {
            case null:
                return EligibilityResult.Eligible;
            case AbilityInputRequirement ability:
                if (!inputs.TryGetValue(ability.AbilityPrefix, out var input))
                {
                    return Result(EligibilityState.Unresolved, new("requirement.input-missing",
                        "The required explicit ability input has not been assigned.",
                        new("ability-input", ability.AbilityPrefix, null), []));
                }
                return input >= ability.AtLeast ? EligibilityResult.Eligible
                    : Result(EligibilityState.Unmet, new("requirement.unmet",
                        $"The required ability input is at least {ability.AtLeast}.", subject,
                        [new("ability-input", ability.AbilityPrefix, null)]));
            case StatisticValueRequirement statistic:
                var result = view.Statistics.SingleOrDefault(value => value.Id == statistic.StatisticId);
                if (result?.Value is null)
                {
                    var cycle = result?.CalculationIssues.FirstOrDefault(issue => issue.Code == "calculation.cycle");
                    return Result(EligibilityState.Unresolved, new(cycle is null ? "requirement.dependency-unresolved" : "requirement.cycle",
                        "A required statistic dependency is unresolved.", subject,
                        cycle?.Dependencies ?? [new("statistic", statistic.StatisticId, null)]));
                }
                return result.Value.Value >= statistic.AtLeast ? EligibilityResult.Eligible
                    : Result(EligibilityState.Unmet, new("requirement.unmet",
                        $"The required statistic is at least {statistic.AtLeast}.", subject,
                        [new("statistic", statistic.StatisticId, null)]));
            default:
                throw new InvalidOperationException("The typed Requirement is not supported by this Ruleset.");
        }
    }

    private static EligibilityResult Result(EligibilityState state, EligibilityReason reason)
    {
        return new(state, Array.AsReadOnly(new[] { reason }));
    }
}
