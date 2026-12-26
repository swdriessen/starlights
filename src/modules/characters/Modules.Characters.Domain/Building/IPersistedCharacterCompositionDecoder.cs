namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Decodes the persisted composition format owned by one registered Ruleset.
/// </summary>
public interface IPersistedCharacterCompositionDecoder
{
    /// <summary>
    /// Deserializes one strict persisted composition without using public JSON options.
    /// </summary>
    /// <param name="json">The stored composition JSON.</param>
    /// <returns>The non-null composition represented by the persisted JSON.</returns>
    ICharacterComposition DeserializePersistedComposition(string json);
}
