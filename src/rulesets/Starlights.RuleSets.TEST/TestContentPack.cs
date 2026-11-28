namespace Starlights.RuleSets.TEST;

/// <summary>
/// Holds the inert test-only declaration interpreted by the synthetic Ruleset.
/// </summary>
public sealed record TestContentPack
{
    internal TestContentPack(string packId, string version, IReadOnlyDictionary<string, string> markers)
    {
        PackId = packId;
        Version = version;
        Markers = markers;
    }

    /// <summary>
    /// Gets the exact source pack identifier.
    /// </summary>
    public string PackId { get; }

    /// <summary>
    /// Gets the exact source pack version.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets inert test markers by exact Element identity.
    /// </summary>
    public IReadOnlyDictionary<string, string> Markers { get; }
}
