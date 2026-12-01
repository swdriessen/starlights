using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

internal sealed record DndHitPointOperationPayload(
    [property: JsonRequired] int Version,
    [property: JsonRequired] string OperationKind,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] string IntentKind,
    [property: JsonRequired] Guid? EntryId,
    [property: JsonRequired] int? TargetClassLevel,
    [property: JsonRequired] Guid? GainId,
    [property: JsonRequired] IReadOnlyList<DndHitPointOperationPayload.Gain> Gains)
{
    internal sealed record Gain(
        [property: JsonRequired] int ClassLevel,
        [property: JsonRequired] string Method,
        [property: JsonRequired] int? RawInput,
        [property: JsonRequired] Guid? GainId);
}
