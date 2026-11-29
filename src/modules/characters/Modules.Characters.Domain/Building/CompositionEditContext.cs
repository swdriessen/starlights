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
/// <param name="Kind">The edit category.</param>
/// <param name="SelectionId">The existing opaque selection identity for Choice edits.</param>
public sealed record CompositionEditContext(CompositionEditKind Kind, string? SelectionId);
