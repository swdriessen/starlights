namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// The generic navigation and completion information derived from one build evaluation.
/// </summary>
public sealed record CharacterBuildSummary(IReadOnlyList<string> StageIds, bool BuildComplete);
