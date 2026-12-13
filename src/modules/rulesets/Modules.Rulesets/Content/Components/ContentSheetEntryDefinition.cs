namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Carries one structurally shared authored sheet entry.
/// </summary>
/// <param name="Id">The stable Element-local entry identity.</param>
/// <param name="Name">The optional authored name template.</param>
/// <param name="Description">The optional authored Markdown template.</param>
/// <param name="Usage">The optional authored usage template.</param>
public sealed record ContentSheetEntryDefinition(
    string Id, string? Name, string? Description, string? Usage);
