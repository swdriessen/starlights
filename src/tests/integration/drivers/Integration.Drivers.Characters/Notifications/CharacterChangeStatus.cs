using System.Text.Json.Serialization;

namespace Starlights.Integration.Drivers.Characters.Notifications;

/// <summary>
/// Identifies the calculation-workflow status announced by a Character notification.
/// </summary>
[JsonConverter(typeof(CharacterChangeStatusConverter))]
public enum CharacterChangeStatus
{
    /// <summary>
    /// The edit was accepted and calculation is pending.
    /// </summary>
    Pending,

    /// <summary>
    /// Calculation completed without a captured failure; this does not imply Sheet Readiness.
    /// </summary>
    Ready,

    /// <summary>
    /// Calculation failed.
    /// </summary>
    Failed
}
