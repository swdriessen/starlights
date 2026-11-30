using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>A single owner-read, current-revision DND F05 build envelope.</summary>
public sealed record DndF05BuildResponse(
    [property: JsonRequired] CharacterBuildResponse Build,
    [property: JsonRequired] DndAdvancementResponse Advancement,
    [property: JsonRequired] DndPartialResults PartialResults,
    [property: JsonRequired] DndChoiceAnnotations ChoiceAnnotations,
    [property: JsonRequired] IReadOnlyList<DndNumericDecisionResponse> NumericDecisions,
    [property: JsonRequired] IReadOnlyList<DndHistoricalClassChoice> HistoricalClassChoices);

/// <summary>Support and class-origin annotations joined to the nested generic build.</summary>
public sealed record DndChoiceAnnotations(
    [property: JsonRequired] IReadOnlyList<DndChoiceAnnotations.Selection> Selections,
    [property: JsonRequired] IReadOnlyList<DndChoiceAnnotations.RetainedAnswer> RetainedAnswers)
{
    /// <summary>The origin of a Selection or retained answer.</summary>
    [JsonConverter(typeof(StrictDndEnumConverter<OriginKind>))]
    public enum OriginKind
    {
        /// <summary>A class-granted decision.</summary>
        Class,
        /// <summary>A non-class decision.</summary>
        Other
    }

    /// <summary>Support annotations for all candidates of one Selection.</summary>
    public sealed record Selection(
        [property: JsonRequired] string SelectionId,
        [property: JsonRequired] OriginKind OriginKind,
        [property: JsonRequired] DndNumericDecisionResponse.ClassOriginValue? ClassOrigin,
        [property: JsonRequired] IReadOnlyList<OptionSupport> OptionSupports);

    /// <summary>Implementation support for one candidate.</summary>
    public sealed record OptionSupport(
        [property: JsonRequired] string OptionId,
        [property: JsonRequired] DndNumericDecisionResponse.ImplementationSupportValue ImplementationSupport);

    /// <summary>Origin and stable occurrence identity for one retained answer.</summary>
    public sealed record RetainedAnswer(
        [property: JsonRequired] string DecisionId,
        [property: JsonRequired] string AnswerId,
        [property: JsonRequired] OriginKind OriginKind,
        [property: JsonRequired] DndNumericDecisionResponse.ClassOriginValue? ClassOrigin,
        [property: JsonRequired] string? AnswerOccurrenceId);
}
