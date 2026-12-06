using System.Collections.Immutable;
using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

/// <summary>
/// Creates an explicitly administrator-owned exact-pair planner and independent detail
/// validator from actual frozen bytes. This factory does not register or activate consumers.
/// </summary>
public static class FighterMigrationRegistration
{
    /// <summary>
    /// Independently verifies the exact source and target, privately copies their immutable
    /// bytes, and constructs the two existing neutral capabilities. The host must separately
    /// declare the same verified descriptor atomically; no client candidate is accepted.
    /// </summary>
    public static (ICharacterMigrationPlanner Planner, ICharacterMigrationPreviewDetailValidator DetailValidator)
        CreateVerified(ImmutableArray<byte> sourceArtifact, ImmutableArray<byte> targetArtifact)
    {
        FighterMigrationArtifacts.Verify(sourceArtifact, targetArtifact);
        var source = ImmutableArray.CreateRange(sourceArtifact.ToArray());
        var target = ImmutableArray.CreateRange(targetArtifact.ToArray());
        return (new FighterMigrationPlanner(source, target), new FighterMigrationPreviewDetailValidator());
    }
}
