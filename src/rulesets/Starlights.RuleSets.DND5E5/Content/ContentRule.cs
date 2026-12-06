namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// The validated bounded Grant, Selection or numeric Rule contract.
/// </summary>
public record ContentRule(string Id, string Kind, string? Target, string? OptionType,
    IReadOnlyList<string> OptionIds, string? Value, bool RequiresArmor,
    RequirementDeclaration? Requirement = null)
{
    internal bool IsProficiencyChoice { get; init; }
}
