using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// A validated Element composed from shared identity, Rules and reusable typed properties.
/// </summary>
public sealed record ContentElement(string Id, string Name, string Type, string? Description, string? SourceId,
    IReadOnlyList<ContentRule> Rules, IReadOnlyList<IElementProperty> Properties, IReadOnlyList<SheetEntry> Entries,
    IReadOnlyDictionary<string, SheetValue> SheetValues, RequirementDeclaration? Requirement,
    IReadOnlyList<CharacterOptionGroupDefinition> CharacterOptions, bool? OptionDefault,
    IReadOnlyList<IContentElementComponent> Components)
{
    /// <summary>
    /// Gets validated author-defined tags.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Reads a supported composition contract without reinterpreting raw JSON.
    /// </summary>
    public T? Property<T>() where T : class, IElementProperty
    {
        return Properties.OfType<T>().SingleOrDefault();
    }

    /// <summary>
    /// Reads one attached common component by exact type, or null when absent.
    /// </summary>
    /// <typeparam name="T">The shared or Ruleset-registered component type.</typeparam>
    public T? GetComponent<T>() where T : class, IContentElementComponent
    {
        return Components.OfType<T>().SingleOrDefault();
    }

    /// <summary>
    /// Orders elements by authored semantic sorting while retaining declaration order for unsorted elements.
    /// </summary>
    public static IReadOnlyList<ContentElement> SortSemantically(IEnumerable<ContentElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var candidates = elements.Select(element => (Element: element,
            element.GetComponent<ContentSortingComponent>()?.Order)).ToArray();
        var ordered = candidates.OrderBy(candidate => candidate.Order is null)
            .ThenBy(candidate => candidate.Order ?? 0)
            .ThenBy(candidate => candidate.Order is null ? string.Empty : candidate.Element.Id,
                StringComparer.Ordinal);
        return Array.AsReadOnly(ordered.Select(candidate => candidate.Element).ToArray());
    }
}
