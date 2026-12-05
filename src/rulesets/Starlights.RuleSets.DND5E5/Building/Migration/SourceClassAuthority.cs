namespace Starlights.RuleSets.DND5E5.Building.Migration;

/// <summary>
/// Owner-scoped authority evidence supplied by orchestration, never inferred from composition.
/// CompositionOnly means orchestration independently ruled out legacy class authority.
/// This value is not an authorization credential.
/// </summary>
public sealed record SourceClassAuthority(Guid OwnerId, Guid CharacterId, SourceClassOrigin Origin);
