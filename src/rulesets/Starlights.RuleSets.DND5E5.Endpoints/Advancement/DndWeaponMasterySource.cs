using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// The exact retained class answer occurrence granting a weapon mastery.
/// </summary>
public sealed record DndWeaponMasterySource(
    [property: JsonRequired] string SelectionId,
    [property: JsonRequired] string AnswerId,
    [property: JsonRequired] string AnswerOccurrenceId);
