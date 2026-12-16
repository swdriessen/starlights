namespace Starlights.Integration.Drivers.Characters.Manage;

/// <summary>
/// Stores successful Character creation state shared by a host's driver and steps.
/// </summary>
public sealed class CharacterCreationDriverContext : IDriverContext
{
    /// <summary>
    /// Gets or sets the identifier most recently validated by the creation driver.
    /// </summary>
    public Guid? LastCreatedCharacterId { get; set; }
}
