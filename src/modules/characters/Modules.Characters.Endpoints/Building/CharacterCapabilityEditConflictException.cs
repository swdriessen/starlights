namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Identifies a safe, typed conflict for a capability-owned edit.</summary>
public sealed class CharacterCapabilityEditConflictException(string code) : Exception("The Character capability edit cannot be applied.")
{
    /// <summary>Gets the stable conflict code.</summary>
    public string Code { get; } = code;
}
