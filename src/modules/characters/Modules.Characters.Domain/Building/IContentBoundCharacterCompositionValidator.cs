namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Validates a composition using the exact content binding owned by its Character build.</summary>
public interface IContentBoundCharacterCompositionValidator
{
    /// <summary>
    /// Performs the Ruleset's normal structural validation and any exact-binding-specific validation.
    /// </summary>
    /// <param name="content">The immutable content binding for this build.</param>
    /// <param name="composition">The candidate composition to validate.</param>
    void Validate(CharacterContentBinding content, ICharacterComposition composition);
}
