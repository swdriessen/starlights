namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Describes the current disposition of a retained player answer.
/// </summary>
public enum AnswerState
{
    /// <summary>The answer is offered, valid and contributes its effects.</summary>
    Active,

    /// <summary>The decision remains available, but this answer is not currently valid.</summary>
    Invalid,

    /// <summary>The answer's original decision is not currently offered.</summary>
    Dormant
}
