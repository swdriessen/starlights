using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Mastery kinds representable by the DND weapon adapter.
/// </summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndWeaponMasteryKind>))]
public enum DndWeaponMasteryKind { Cleave, Graze, Nick, Push, Sap, Slow, Topple, Vex }
