using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Carries the structurally shared sheet presentation declarations for one Element.
/// </summary>
/// <param name="Entries">The authored entries in declaration order.</param>
/// <param name="Values">The cloned named presentation values.</param>
public sealed record ContentSheetComponent(
    IReadOnlyList<ContentSheetEntryDefinition> Entries,
    IReadOnlyDictionary<string, JsonElement> Values) : IContentElementComponent;
