using Starlights.Modules.Characters.Endpoints.Building;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Returns a safe lifecycle state, saved gain intent and current authoritative DND build.</summary>
public sealed record DndHitPointOperationResponse(
    Guid OperationId,
    DndHitPointOperationState LifecycleState,
    long ExpectedRevision,
    long? AcceptedRevision,
    string? ProcessingStatus,
    DndF05BuildResponse Build,
    IReadOnlyList<DndHitPointGainResponse> Gains);

/// <summary>One stable lifecycle state for the DND HP operation API.</summary>
[JsonConverter(typeof(StrictDndEnumConverter<DndHitPointOperationState>))]
public enum DndHitPointOperationState
{
    /// <summary>A complete saved preview awaiting explicit confirmation or cancellation.</summary>
    PreviewReady,

    /// <summary>The saved preview's expected Character revision or pin is no longer current.</summary>
    PreviewStale,

    /// <summary>The saved preview was cancelled without applying its proposed gains.</summary>
    PreviewCancelled,

    /// <summary>The operation was accepted as one durable Character revision.</summary>
    Accepted
}

/// <summary>One complete gain intent/result saved by an operation or accepted in a Character revision.</summary>
public sealed record DndHitPointGainResponse(
    int ClassLevel,
    string Method,
    int? RawInput,
    Guid? GainId,
    int? AcceptedBase);
