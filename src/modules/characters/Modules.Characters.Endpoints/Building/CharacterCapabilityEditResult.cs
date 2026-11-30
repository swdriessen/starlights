using Starlights.Modules.Characters.Data;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Combines one current owner-scoped snapshot with the submitted operation's original receipt.</summary>
public sealed record CharacterCapabilityEditResult(CharacterEditState State, long AcceptedRevision);
