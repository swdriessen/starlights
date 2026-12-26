using System.Text.Json;

namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// Trusted planner's allowlisted, versioned owner-facing preview, not a candidate composition.
/// Classification is applicable, not-applicable, invalid or unresolved; target validation is
/// valid, invalid, unresolved or not-evaluated.
/// </summary>
public sealed record CharacterMigrationPreviewInfo(string SourceClassification, string TargetValidation,
    string DetailKind, int DetailVersion, JsonElement Detail);
