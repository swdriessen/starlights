using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// A replaceable calculation boundary for exercising accepted work and interruption.
/// </summary>
public interface ICharacterSheetCalculation
{
    /// <summary>
    /// Calculates from an immutable accepted snapshot, without a browser cancellation token.
    /// </summary>
    Task<CharacterSheetResponse?> CalculateAsync(ICharacterBuildRules rules, ICharacterComposition composition);
}
