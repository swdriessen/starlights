using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// An occurrence-qualified decision with current eligible candidates and retained recorded answers.
/// </summary>
public sealed record Selection(string Id, string Name, int? Count, IReadOnlyList<string> Answers,
    IReadOnlyList<ContentElement> Options, bool IsPackage, string? OriginId = null,
    IReadOnlyList<RecordedAnswer>? RecordedAnswers = null,
    IReadOnlyList<CandidateEvaluation>? CandidateEvaluations = null)
{
    internal SelectionContentRule? Declaration { get; init; }

    internal RequirementDeclaration? RuleRequirement => Declaration?.Requirement;

    internal SelectionContentRule? SelectionRule => Declaration;

    /// <summary>Gets the number of retained answers, including invalid and excess intent.</summary>
    public int RecordedCount => Answers.Count;

    /// <summary>Gets the remaining required answer count after valid active answers.</summary>
    public int? RemainingCount => Count is { } count ? Math.Max(0, count - (RecordedAnswers?.Count(answer => answer.State == AnswerState.Active) ?? 0)) : null;

    /// <summary>Gets the number of retained answers beyond the declared Selection count.</summary>
    public int? ExcessCount => Count is { } count ? Math.Max(0, Answers.Count - count) : null;

    /// <summary>Gets the projected retained-answer status for this available decision.</summary>
    public IReadOnlyList<RecordedAnswer> AnswerStatuses => RecordedAnswers ?? [];

    /// <summary>Gets candidate eligibility results independently from the selectable options.</summary>
    public IReadOnlyList<CandidateEvaluation> CandidateResults => CandidateEvaluations ?? [];
}
