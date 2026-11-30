using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Whether retained mastery intent contributes to this weapon in the current snapshot.
/// </summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndWeaponMasteryState>))]
public enum DndWeaponMasteryState { Absent, Resolved, Unavailable, Unsupported }
