using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// A numeric result with occurrence-qualified evidence; null means unresolved, never zero.
/// </summary>
public sealed record Statistic(string Id, string Name, int? Value, IReadOnlyList<string> Sources,
    IReadOnlyList<EligibilityReason>? Issues = null)
{
    /// <summary>Gets calculation reasons; an empty list means no unresolved calculation was reported.</summary>
    public IReadOnlyList<EligibilityReason> CalculationIssues => Issues ?? [];
}
