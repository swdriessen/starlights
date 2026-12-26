using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A capability request whose comparison pin is part of its concrete serialized payload.</summary>
public interface ICharacterCapabilityEditRequest : ICharacterEditRequest
{
    /// <summary>Gets the exact expected content binding without selecting a new binding.</summary>
    CharacterContentBinding ExpectedContent { get; }
}
