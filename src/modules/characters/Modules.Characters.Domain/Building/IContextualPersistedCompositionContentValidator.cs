namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Adds row-bound validation to the same registered exact-key persisted-content validator.
/// </summary>
public interface IContextualPersistedCompositionContentValidator : IPersistedCompositionContentValidator
{
    /// <summary>Validates persisted or final tentative facts against trusted storage identity and revision.</summary>
    void ValidatePersistedComposition(ICharacterComposition composition, CharacterCompositionValidationContext context);
}
