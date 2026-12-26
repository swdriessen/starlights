namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Identifies the persistence boundary at which receipt evidence is checked.</summary>
public enum CharacterOperationEvidencePhase
{
    /// <summary>A previously committed composition.</summary>
    Persisted,

    /// <summary>A direct edit that cannot introduce generated gains.</summary>
    DirectCandidate,

    /// <summary>A confirmation with its own transaction-read provisional preview.</summary>
    ConfirmCandidate
}
