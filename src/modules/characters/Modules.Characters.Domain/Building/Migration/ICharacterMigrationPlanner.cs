using System.Collections.Immutable;

namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// Trusted exact-pair Ruleset planner. Implementations must strictly decode and validate
/// the source, classify authority and every fact, perform the complete lossless crosswalk,
/// validate the exact target and bind truthful provenance to owner/operation/revisions.
/// No implementation is registered implicitly; missing or conflicting providers fail closed.
/// </summary>
public interface ICharacterMigrationPlanner
{
    /// <summary>
    /// Gets the single exact policy served by this provider.
    /// </summary>
    CharacterMigrationPair Pair { get; }

    /// <summary>
    /// Plans against only the protected source and independently verified immutable bytes.
    /// Execution is repeated inside the approval transaction; it must not write external
    /// state or acquire unprotected mutable inputs.
    /// </summary>
    Task<CharacterMigrationPlan> PlanAsync(CharacterMigrationPlanningContext context,
        ImmutableArray<byte> sourceArtifact, ImmutableArray<byte> targetArtifact,
        CancellationToken cancellationToken);
}
