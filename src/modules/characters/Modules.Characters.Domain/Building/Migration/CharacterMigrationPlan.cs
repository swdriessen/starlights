namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// Complete trusted planner output, never a client candidate or validation flag.
/// CanonicalMaterial binds crosswalk/issues/provenance; IdentityMaterial binds the
/// deterministic domain identities. OutcomePayload is the immutable accepted outcome.
/// Persistence independently validates and snapshots the candidate before using it.
/// </summary>
public sealed record CharacterMigrationPlan(ICharacterComposition? Composition,
    IReadOnlyList<CharacterMigrationIssue> Issues, string CanonicalMaterial,
    string IdentityMaterial, string OutcomePayload)
{
    /// <summary>
    /// Gets the planner's explicitly allowlisted owner-facing information.
    /// A missing value cannot authorize migration.
    /// </summary>
    public CharacterMigrationPreviewInfo? Preview { get; init; }
}
