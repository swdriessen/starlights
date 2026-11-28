namespace Starlights.Modules.Characters.Domain.Characters;

/// <summary>Identifies an exact Character binding without an available build policy.</summary>
public sealed class UnsupportedCharacterBuildException(string message) : Exception(message);
