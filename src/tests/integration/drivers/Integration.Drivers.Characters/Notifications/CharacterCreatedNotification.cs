using System.Text.Json.Serialization;

namespace Starlights.Integration.Drivers.Characters.Notifications;

/// <summary>
/// Identifies a newly persisted Ruleset-bound Character without private Character content.
/// </summary>
public sealed record CharacterCreatedNotification
{
    /// <summary>
    /// Creates a validated creation notification.
    /// </summary>
    [JsonConstructor]
    public CharacterCreatedNotification(Guid characterId)
    {
        if (characterId == Guid.Empty)
        {
            throw new ArgumentException("A Character notification requires an identity.", nameof(characterId));
        }
        CharacterId = characterId;
    }

    /// <summary>
    /// Gets the Character whose initial state was persisted.
    /// </summary>
    public Guid CharacterId { get; }
}
