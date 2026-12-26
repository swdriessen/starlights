namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Identifies the kind of composition change being reconciled by its Ruleset.</summary>
public enum CompositionEditKind
{
    /// <summary>A saved Choice answer changed.</summary>
    Choice,

    /// <summary>An ability input changed.</summary>
    AbilityInput,

    /// <summary>An ability-generation intent changed.</summary>
    AbilityGeneration,

    /// <summary>A source restriction changed.</summary>
    SourceRestriction,

    /// <summary>An option override changed.</summary>
    OptionOverride,

    /// <summary>An equipment claim changed.</summary>
    EquipmentClaim,

    /// <summary>An equipment allocation changed.</summary>
    EquipmentAllocation,

    /// <summary>A capability-owned edit changed the composition.</summary>
    CapabilityEdit
}

/// <summary>Provides only the common identity of a composition edit.</summary>
public sealed record CompositionEditContext
{
    /// <summary>Creates a composition context for a tentative edit.</summary>
    public CompositionEditContext(CompositionEditKind kind, string? selectionId, EditAcceptanceCandidate acceptance)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        Kind = kind;
        SelectionId = selectionId;
        Acceptance = acceptance;
    }

    /// <summary>Gets the edit category.</summary>
    public CompositionEditKind Kind { get; }

    /// <summary>Gets the existing opaque selection identity for Choice edits.</summary>
    public string? SelectionId { get; }

    /// <summary>Gets the tentative identity of the edit, not an accepted receipt.</summary>
    public EditAcceptanceCandidate Acceptance { get; }
}
