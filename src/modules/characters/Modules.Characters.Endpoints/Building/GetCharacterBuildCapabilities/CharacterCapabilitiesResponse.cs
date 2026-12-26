using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// Identifies the revision and exact binding for a capability discovery result.
/// </summary>
public sealed record CharacterCapabilitiesResponse(long Revision, CharacterContentBinding Content,
    IReadOnlyList<CharacterPublicCapability> Capabilities);
