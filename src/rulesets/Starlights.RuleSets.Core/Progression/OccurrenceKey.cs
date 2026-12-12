namespace Starlights.RuleSets.Core.Progression;

/// <summary>
/// Identifies an occurrence through typed traversal edges, independently of display paths.
/// </summary>
public sealed record OccurrenceKey
{
    private OccurrenceKey(OccurrenceKey? parent, OccurrenceKind kind, string first, string? second)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(first);
        if (second is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(second);
        }

        Parent = parent;
        Kind = kind;
        First = first;
        Second = second;
    }

    /// <summary>Gets the actual parent in the traversed occurrence graph.</summary>
    public OccurrenceKey? Parent { get; }

    /// <summary>Gets the kind of traversal edge.</summary>
    public OccurrenceKind Kind { get; }

    /// <summary>Gets the root, rule, selection, entry or adapter identifier.</summary>
    public string First { get; }

    /// <summary>Gets the target or answer identifier where applicable.</summary>
    public string? Second { get; }

    /// <summary>Creates a root occurrence.</summary>
    public static OccurrenceKey Root(string elementId)
    {
        return new(null, OccurrenceKind.Root, elementId, null);
    }

    /// <summary>Creates a child reached through an authored Grant.</summary>
    public static OccurrenceKey Grant(OccurrenceKey parent, string grantId, string targetElementId)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetElementId);
        return new(parent, OccurrenceKind.Grant, grantId, targetElementId);
    }

    /// <summary>Creates a child reached through an answer to a Selection.</summary>
    public static OccurrenceKey Answer(OccurrenceKey parent, string selectionId, string answerId)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentException.ThrowIfNullOrWhiteSpace(answerId);
        return new(parent, OccurrenceKind.SelectionAnswer, selectionId, answerId);
    }

    /// <summary>Creates a stable host-owned entry anchor.</summary>
    public static OccurrenceKey Entry(OccurrenceKey parent, string entryId)
    {
        ArgumentNullException.ThrowIfNull(parent);
        return new(parent, OccurrenceKind.Entry, entryId, null);
    }

    /// <summary>Creates an adapter-owned Grant that cannot collide with an authored Grant.</summary>
    public static OccurrenceKey AdapterGrant(OccurrenceKey parent, string adapterId, string grantId)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentException.ThrowIfNullOrWhiteSpace(grantId);
        return new(parent, OccurrenceKind.AdapterGrant, adapterId, grantId);
    }
}

/// <summary>Distinguishes the possible occurrence identity components.</summary>
public enum OccurrenceKind
{
    /// <summary>A root Element.</summary>
    Root,
    /// <summary>An authored Grant edge.</summary>
    Grant,
    /// <summary>A selected answer edge.</summary>
    SelectionAnswer,
    /// <summary>A stable host entry.</summary>
    Entry,
    /// <summary>An adapter-owned synthetic Grant.</summary>
    AdapterGrant
}
