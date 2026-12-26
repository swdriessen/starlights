namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// A planner-owned issue with its exact source/target path and blocking disposition.
/// </summary>
public sealed record CharacterMigrationIssue(string Code, string Path, bool Blocking);
