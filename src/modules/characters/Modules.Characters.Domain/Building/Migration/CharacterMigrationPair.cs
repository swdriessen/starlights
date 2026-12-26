namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// Exact trusted migration policy registration; never a floating target version.
/// </summary>
public sealed record CharacterMigrationPair(string RulesetId, CharacterContentBinding Source,
    CharacterContentBinding Target, string PolicyVersion, int SchemaVersion);
