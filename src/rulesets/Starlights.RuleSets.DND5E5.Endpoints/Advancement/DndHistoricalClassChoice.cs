using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Read-only retained class intent from the exact historical F05 binding.</summary>
public sealed record DndHistoricalClassChoice(
    [property: JsonRequired] string SelectionId,
    [property: JsonRequired] DndNumericDecisionResponse.ClassOriginValue ClassOrigin,
    [property: JsonRequired] DndHistoricalClassChoice.ChoiceState State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons,
    [property: JsonRequired] IReadOnlyList<DndHistoricalClassChoice.Answer> Answers)
{
    /// <summary>A persisted answer and its opaque stable occurrence identity.</summary>
    public sealed record Answer(
        [property: JsonRequired] string AnswerId,
        [property: JsonRequired] string AnswerName,
        [property: JsonRequired] string AnswerOccurrenceId);

    /// <summary>Historical intent is not treated as an applied contribution.</summary>
    [JsonConverter(typeof(StrictDndEnumConverter<ChoiceState>))]
    public enum ChoiceState
    {
        /// <summary>The granting context is inactive.</summary>
        Dormant,

        /// <summary>A live choice exceeds its known capacity.</summary>
        Invalid,

        /// <summary>Qualification and effects are not independently verified.</summary>
        Unresolved
    }
}
