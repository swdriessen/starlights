namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Describes a publication Source declared by a content pack.
/// </summary>
/// <param name="Id">The stable Source identifier.</param>
/// <param name="Name">The Source display name.</param>
public sealed record SourceDocument(string Id, string Name);
