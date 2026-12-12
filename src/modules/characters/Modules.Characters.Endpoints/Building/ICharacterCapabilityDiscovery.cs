using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Discovers public capability contracts for an already owner-scoped, validated snapshot.</summary>
public interface ICharacterCapabilityDiscovery
{
    /// <summary>Returns only capabilities supported by the exact saved binding.</summary>
    IReadOnlyList<CharacterPublicCapability> Discover(CharacterEditState state);
}

/// <summary>Identifies one versioned public capability contract.</summary>
public sealed record CharacterPublicCapability(string Id, int Version);

/// <summary>Identifies the revision and exact binding for a capability discovery result.</summary>
public sealed record CharacterCapabilitiesResponse(long Revision, CharacterContentBinding Content,
    IReadOnlyList<CharacterPublicCapability> Capabilities);
