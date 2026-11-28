namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Explains one eligibility, completion, or readiness result.
/// </summary>
public sealed record EligibilityReason(
    string Code,
    string Message,
    DiagnosticSubject Subject,
    IReadOnlyList<DiagnosticSubject> Dependencies);
