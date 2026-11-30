using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A DND-owned, occurrence-bound numeric feat decision from the envelope's current revision.
/// </summary>
public sealed record DndNumericDecisionResponse(
    [property: JsonRequired] string SelectionId,
    [property: JsonRequired] DndNumericDecisionResponse.ClassOriginValue ClassOrigin,
    [property: JsonRequired] string FeatId,
    [property: JsonRequired] string AnswerOccurrenceId,
    [property: JsonRequired] string ChildDecisionId,
    [property: JsonRequired] DndNumericDecisionResponse.ParentRelationshipState ParentRelationship,
    [property: JsonRequired] DndNumericDecisionResponse.ParentEligibilityValue? ParentEligibility,
    [property: JsonRequired] DndNumericDecisionResponse.ImplementationSupportValue ImplementationSupport,
    [property: JsonRequired] DndNumericDecisionResponse.AvailabilityValue Availability,
    [property: JsonRequired] IReadOnlyList<DndNumericDecisionResponse.AllowedAbility> AllowedAbilities,
    [property: JsonRequired] IReadOnlyList<DndNumericDecisionResponse.Option> Options,
    [property: JsonRequired] int Maximum,
    [property: JsonRequired] DndNumericDecisionResponse.DecisionState State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons,
    [property: JsonRequired] DndNumericDecisionResponse.RetainedIntent? Intent)
{
    /// <summary>The stable tuple of a class Selection.</summary>
    public sealed record ClassOriginValue(
        [property: JsonRequired] Guid EntryId,
        [property: JsonRequired] IReadOnlyList<string> GrantPath,
        [property: JsonRequired] string DecisionId);

    /// <summary>The retained feat's relationship to its parent answer.</summary>
    [JsonConverter(typeof(StrictDndEnumConverter<ParentRelationshipState>))]
    public enum ParentRelationshipState
    {
        /// <summary>The parent currently records this feat.</summary>
        Selected,
        /// <summary>The parent records another answer.</summary>
        Replaced,
        /// <summary>No parent answer is recorded.</summary>
        Absent
    }

    /// <summary>Independently evaluated parent eligibility and safe reasons.</summary>
    public sealed record ParentEligibilityValue(
        [property: JsonRequired] QualificationState State,
        [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);

    /// <summary>The parent prerequisite outcome.</summary>
    [JsonConverter(typeof(StrictDndEnumConverter<QualificationState>))]
    public enum QualificationState
    {
        /// <summary>The parent qualifies.</summary>
        Eligible,
        /// <summary>A prerequisite is not met.</summary>
        Unmet,
        /// <summary>A prerequisite cannot be established.</summary>
        Unresolved
    }

    /// <summary>Implementation support, separate from eligibility.</summary>
    public sealed record ImplementationSupportValue(
        [property: JsonRequired] SupportState State,
        [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);

    /// <summary>The implementation support outcome.</summary>
    [JsonConverter(typeof(StrictDndEnumConverter<SupportState>))]
    public enum SupportState
    {
        /// <summary>All required mechanics are implemented.</summary>
        Supported,
        /// <summary>A required implementation is missing.</summary>
        Unsupported,
        /// <summary>Support cannot be established.</summary>
        Unresolved
    }

    /// <summary>Current edit availability and safe reasons.</summary>
    public sealed record AvailabilityValue(
        [property: JsonRequired] AvailabilityState State,
        [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);

    /// <summary>The edit availability outcome.</summary>
    [JsonConverter(typeof(StrictDndEnumConverter<AvailabilityState>))]
    public enum AvailabilityState
    {
        /// <summary>The child can be submitted subject to server revalidation.</summary>
        Available,
        /// <summary>The child cannot currently be submitted.</summary>
        Unavailable,
        /// <summary>The current availability is unresolved.</summary>
        Unresolved
    }

    /// <summary>An exact pinned Ability and its server-provided label.</summary>
    public sealed record AllowedAbility(
        [property: JsonRequired] string AbilityId,
        [property: JsonRequired] string Label);

    /// <summary>A declared count of distinct Abilities and amount for each.</summary>
    public sealed record Option(
        [property: JsonRequired] int Count,
        [property: JsonRequired] int Amount);

    /// <summary>The current child state; retained intent is separate.</summary>
    [JsonConverter(typeof(StrictDndEnumConverter<DecisionState>))]
    public enum DecisionState
    {
        /// <summary>The available child has no retained intent.</summary>
        Missing,
        /// <summary>Retained intent and current calculations are valid.</summary>
        Valid,
        /// <summary>The parent or retained intent is invalid.</summary>
        Invalid,
        /// <summary>A dependency or current calculation is unresolved.</summary>
        Unresolved,
        /// <summary>The retained child is dormant or its parent was replaced.</summary>
        Inactive
    }

    /// <summary>The original ordered numeric intent.</summary>
    public sealed record RetainedIntent(
        [property: JsonRequired] IReadOnlyList<Increase> Increases);

    /// <summary>One requested increase and its nullable current contribution.</summary>
    public sealed record Increase(
        [property: JsonRequired] string AbilityId,
        [property: JsonRequired] int Amount,
        [property: JsonRequired] int? Applied,
        [property: JsonRequired] int? Suppressed,
        [property: JsonRequired] string Source);
}
