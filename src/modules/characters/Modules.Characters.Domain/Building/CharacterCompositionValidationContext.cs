namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Binds validation to a trusted stored row or a tentative atomic write, never to payload identity.
/// Construction is not authorization or evidence of a committed operation.
/// </summary>
public sealed record CharacterCompositionValidationContext
{
    private CharacterCompositionValidationContext(Guid characterId, Guid ownerId, string rulesetId,
        CharacterContentBinding content, long revision, string rawPackSha256,
        EditAcceptanceCandidate? acceptance, bool migrationCandidate)
    {
        if (characterId == Guid.Empty || ownerId == Guid.Empty || string.IsNullOrWhiteSpace(rulesetId)
            || content is null || revision < 0 || rawPackSha256 is not { Length: 64 }
            || rawPackSha256.Any(value => !(value is >= '0' and <= '9' or >= 'A' and <= 'F')))
        {
            throw new CompositionContentValidatorConfigurationException("The trusted composition validation context is invalid.");
        }
        CharacterId = characterId;
        OwnerId = ownerId;
        RulesetId = rulesetId;
        Content = content;
        Revision = revision;
        RawPackSha256 = rawPackSha256;
        Acceptance = acceptance;
        IsMigrationCandidate = migrationCandidate;
    }

    /// <summary>Gets the actual owning Character identity.</summary>
    public Guid CharacterId { get; }

    /// <summary>Gets the actual row owner.</summary>
    public Guid OwnerId { get; }

    /// <summary>Gets the actual Ruleset identity.</summary>
    public string RulesetId { get; }

    /// <summary>Gets the exact trusted binding.</summary>
    public CharacterContentBinding Content { get; }

    /// <summary>Gets the stored revision, or tentative checked accepted revision.</summary>
    public long Revision { get; }

    /// <summary>Gets the independently verified provider artifact digest.</summary>
    public string RawPackSha256 { get; }

    /// <summary>Gets the tentative write identity, absent for a persisted snapshot.</summary>
    public EditAcceptanceCandidate? Acceptance { get; }

    /// <summary>Gets whether this is the separate pin-changing migration candidate.</summary>
    public bool IsMigrationCandidate { get; }

    /// <summary>Creates a context from an actual owner-matched persisted row.</summary>
    public static CharacterCompositionValidationContext Persisted(Guid characterId, Guid ownerId, string rulesetId,
        CharacterContentBinding content, long revision, string rawPackSha256)
    {
        return new(characterId, ownerId, rulesetId, content, revision, rawPackSha256, null, false);
    }

    /// <summary>Creates a context for the final reconciled candidate of an atomic edit or migration.</summary>
    public static CharacterCompositionValidationContext Tentative(Guid characterId, Guid ownerId, string rulesetId,
        CharacterContentBinding content, string rawPackSha256, EditAcceptanceCandidate acceptance, bool migrationCandidate)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        return new(characterId, ownerId, rulesetId, content, acceptance.AcceptedRevision, rawPackSha256,
            acceptance, migrationCandidate);
    }
}
