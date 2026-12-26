namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// Complete protected source read set. LegacyClassCount is an independently read
/// existence result, not an inference from composition. Planners may not read other
/// mutable inputs outside this snapshot.
/// </summary>
public sealed record CharacterMigrationSource
{
    /// <summary>
    /// Gets the same Character identity throughout migration.
    /// </summary>
    public required Guid CharacterId { get; init; }

    /// <summary>
    /// Gets the independently read current owner.
    /// </summary>
    public required Guid OwnerId { get; init; }

    /// <summary>
    /// Gets the canonical saved Ruleset.
    /// </summary>
    public required string RulesetId { get; init; }

    /// <summary>
    /// Gets the preserved Character name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the exact saved content pin.
    /// </summary>
    public required CharacterContentBinding Content { get; init; }

    /// <summary>
    /// Gets the expected source revision.
    /// </summary>
    public required long Revision { get; init; }

    /// <summary>
    /// Gets complete persisted source composition without normalization.
    /// </summary>
    public required string Composition { get; init; }

    /// <summary>
    /// Gets navigation preserved verbatim by persistence.
    /// </summary>
    public string? NavigationJson { get; init; }

    /// <summary>
    /// Gets saved processing status.
    /// </summary>
    public required string Status { get; init; }

    /// <summary>
    /// Gets the last saved operation identity.
    /// </summary>
    public Guid? OperationId { get; init; }

    /// <summary>
    /// Gets the saved failure.
    /// </summary>
    public string? Failure { get; init; }

    /// <summary>
    /// Gets the saved sheet, included in the protected read set.
    /// </summary>
    public string? Sheet { get; init; }

    /// <summary>
    /// Gets its saved revision.
    /// </summary>
    public long? SheetRevision { get; init; }

    /// <summary>
    /// Gets the complete legacy class-component existence/count result.
    /// Any nonzero count blocks migration.
    /// </summary>
    public required int LegacyClassCount { get; init; }
}
