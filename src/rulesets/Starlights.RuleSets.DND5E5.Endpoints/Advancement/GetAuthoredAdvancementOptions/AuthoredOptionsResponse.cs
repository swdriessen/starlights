using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Revision-qualified authored level options.
/// </summary>
public sealed record AuthoredOptionsResponse(long Revision, CharacterContentBinding Content, AuthoredLevelOptions Options);
