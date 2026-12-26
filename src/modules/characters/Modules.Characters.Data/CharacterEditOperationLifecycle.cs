namespace Starlights.Modules.Characters.Data;

/// <summary>Stable lifecycle values for the neutral Character edit operation envelope.</summary>
public static class CharacterEditOperationLifecycle
{
    /// <summary>An operation whose Character edit has been accepted.</summary>
    public const string Accepted = "Accepted";

    /// <summary>A prepared operation that can still be confirmed or cancelled.</summary>
    public const string PreviewReady = "PreviewReady";

    /// <summary>A prepared operation whose expected Character revision or pin is no longer current.</summary>
    public const string PreviewStale = "PreviewStale";

    /// <summary>A prepared operation that was cancelled before acceptance.</summary>
    public const string PreviewCancelled = "PreviewCancelled";
}

/// <summary>Existing post-accept processing statuses stored separately from operation lifecycle.</summary>
public static class CharacterEditOperationStatuses
{
    /// <summary>The accepted edit is awaiting calculation.</summary>
    public const string Pending = "pending";

    /// <summary>The accepted edit completed successfully.</summary>
    public const string Ready = "ready";

    /// <summary>The accepted edit completed with a visible failure.</summary>
    public const string Failed = "failed";
}
