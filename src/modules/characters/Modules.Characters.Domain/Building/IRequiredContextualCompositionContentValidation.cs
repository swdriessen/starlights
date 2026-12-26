namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Requires contextual capability on the existing validator for an exact binding, regardless of payload version.
/// </summary>
public interface IRequiredContextualCompositionContentValidation
{
    /// <summary>Gets the existing required validator key that must support trusted context, or null.</summary>
    CharacterCapabilityKey? RequiredContextualValidatorFor(CharacterContentBinding content);
}
