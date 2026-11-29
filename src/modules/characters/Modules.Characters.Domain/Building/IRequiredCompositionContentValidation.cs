namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Declares exact persisted-composition validators required by one Ruleset binding.</summary>
public interface IRequiredCompositionContentValidation
{
    /// <summary>Gets the exact validator capability keys required by this Ruleset.</summary>
    IReadOnlyList<CharacterCapabilityKey> RequiredValidatorKeys { get; }

    /// <summary>Gets the validator key required for this exact content binding, or null when none applies.</summary>
    CharacterCapabilityKey? RequiredValidatorFor(CharacterContentBinding content);
}
