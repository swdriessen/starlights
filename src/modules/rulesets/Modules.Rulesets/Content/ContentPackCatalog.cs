namespace Starlights.RuleSets.Core.Content;

/// <summary>Stores commonly validated packs by their exact identity.</summary>
public sealed class ContentPackCatalog
{
    private readonly Dictionary<(string Id, string Version), ContentPackDocument> _packs = [];

    /// <summary>Determines whether an exact pack identity is present.</summary>
    public bool Contains(string id, string version)
    {
        return _packs.ContainsKey((id, version));
    }

    /// <summary>Adds a pack without applying Character admission policy.</summary>
    public void Add(ContentPackDocument pack)
    {
        if (!_packs.TryAdd((pack.Id, pack.Version), pack))
        {
            throw new InvalidOperationException("Bundled content duplicates an exact pack identity.");
        }
    }

    /// <summary>Gets a pack by its exact identity.</summary>
    public ContentPackDocument GetRequired(string id, string version)
    {
        return _packs[(id, version)];
    }
}
