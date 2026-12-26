using System.Text.Json.Serialization;

namespace Starlights.Integration.Drivers.Characters.Notifications;

/// <summary>
/// Contains the public invalidation fields received by a Character owner.
/// </summary>
public sealed record CharacterChangedNotification
{
    /// <summary>
    /// Creates a validated notification without private Character content.
    /// </summary>
    [JsonConstructor]
    public CharacterChangedNotification(Guid characterId, long revision, CharacterChangeStatus status)
    {
        if (characterId == Guid.Empty)
        {
            throw new ArgumentException("A Character notification requires an identity.", nameof(characterId));
        }
        ArgumentOutOfRangeException.ThrowIfNegative(revision);
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }
        CharacterId = characterId;
        Revision = revision;
        Status = status;
    }

    /// <summary>
    /// Gets the Character whose saved state changed.
    /// </summary>
    public Guid CharacterId { get; }

    /// <summary>
    /// Gets the accepted revision associated with this notification.
    /// </summary>
    public long Revision { get; }

    /// <summary>
    /// Gets the calculation-workflow status, not the Character's completion or readiness state.
    /// </summary>
    public CharacterChangeStatus Status { get; }
}
