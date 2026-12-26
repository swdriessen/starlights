namespace Starlights.Integration.Drivers.Characters;

/// <summary>
/// Stores successful Character creation state shared by a host's drivers and steps.
/// </summary>
public sealed class CharactersDriverContext : IDriverContext
{
    /// <summary>
    /// Gets or sets the identifier most recently validated by the creation driver.
    /// </summary>
    public Guid? LastCreatedCharacterId { get; set; }
}
