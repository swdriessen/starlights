namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Projects retained player intent without persisting derived status.
/// </summary>
public sealed record RecordedAnswer(
    string DecisionId,
    string AnswerId,
    AnswerState State,
    IReadOnlyList<EligibilityReason> Reasons);
