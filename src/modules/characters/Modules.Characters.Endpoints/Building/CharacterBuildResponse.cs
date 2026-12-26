using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>An authoritative revision-qualified build snapshot; acceptedRevision identifies a submitted operation's original receipt.</summary>
public sealed record CharacterBuildResponse(
    Guid CharacterId, string Name, long Revision, string Status, Guid? OperationId, string? Failure,
    bool BuildComplete, bool SheetReady, IReadOnlyList<CharacterSelectionResponse> Selections,
    IReadOnlyList<CharacterAbilityResponse> Abilities, IReadOnlyList<CharacterEquipmentClaimResponse> EquipmentClaims,
    IReadOnlyList<CharacterOwnedItemResponse> OwnedItems, string? ArmorId, string? WeaponId,
    CharacterSheetResponse? Sheet, IReadOnlyList<int> AbilityInputOptions,
    CharacterAbilityGenerationResponse AbilityGeneration, long? AcceptedRevision = null)
{
    /// <summary>Gets the exact immutable content pin.</summary>
    [JsonRequired]
    public required CharacterBuildContentResponse Content { get; init; }

    /// <summary>Gets the accepted shared navigation and personal details.</summary>
    [JsonRequired]
    public required CharacterNavigationResponse Navigation { get; init; }

    /// <summary>Gets ordered Ruleset-provided stages and sections.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterBuildStageResponse> Stages { get; init; }

    /// <summary>Gets only Sources authorized by the exact pinned content.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterSourceResponse> Sources { get; init; }

    /// <summary>Gets explicitly offered Character Option groups.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterOptionGroupResponse> CharacterOptionGroups { get; init; }

    /// <summary>Gets active, invalid and dormant player intent.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterRecordedAnswerResponse> RetainedAnswers { get; init; }

    /// <summary>Gets issues that prevent current build completion.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterReasonResponse> CompletionIssues { get; init; }

    /// <summary>Gets calculation and accepted-operation readiness issues.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterReasonResponse> ReadinessIssues { get; init; }
}
