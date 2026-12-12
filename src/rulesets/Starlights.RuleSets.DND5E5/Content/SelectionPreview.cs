namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// A read-only preview against exactly one interpreted pack.
/// </summary>
public sealed record SelectionPreview(string PackId, string Version,
    IReadOnlyList<SelectionPreviewMatch> Matches, IReadOnlyList<string> MissingIds)
{
    /// <summary>
    /// Gets whether all explicit identities resolved in this pack.
    /// </summary>
    public bool IsSuccess => MissingIds.Count == 0;
}
