namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Resolves one exact registered content validator without fallback.</summary>
public interface IPersistedCompositionContentValidatorResolver
{
    /// <summary>Resolves and verifies the validator for the requested exact capability and composition type.</summary>
    IPersistedCompositionContentValidator ResolveRequired(
        CharacterCapabilityKey key,
        Type expectedCompositionType);
}
