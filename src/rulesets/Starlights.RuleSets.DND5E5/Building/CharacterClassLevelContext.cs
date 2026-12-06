using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Building.Migration;

namespace Starlights.RuleSets.DND5E5.Building;

// Only the currently supported, validated single-Fighter composition can establish
// a production context. The sum itself deliberately does not assume one class.
internal sealed class CharacterClassLevelContext
{
    private CharacterClassLevelContext(IReadOnlyList<FighterAdvancementFacts.ClassEntry> entries, int level)
    {
        Entries = entries;
        CharacterLevel = level;
    }

    internal IReadOnlyList<FighterAdvancementFacts.ClassEntry> Entries { get; }
    internal int CharacterLevel { get; }

    internal static CharacterClassLevelContext? Resolve(ValidatedFighterRootContext root)
    {
        return root.Active ? new(root.Entries, Sum(root.Entries, complete: true)!.Value) : null;
    }

    internal static CharacterClassLevelContext? Resolve(BuildFacts facts, ContentPack pack, string classSelection)
    {
        if (facts.Advancement is not { } advancement)
        {
            return null;
        }

        advancement.ValidateStructure();
        var active = advancement.Entries.Where(entry => entry.Active).ToArray();
        if (active.Length != 1 || active[0].ClassElementId != "srd521:class:fighter"
            || active[0].GrantOccurrence != classSelection
            || !pack.Elements.TryGetValue(active[0].ClassElementId, out var element) || element.Type != "class"
            || element.SourceId is null || facts.SourceIds is null
            || !facts.SourceIds.Contains(element.SourceId, StringComparer.Ordinal)
            || !facts.Choices.TryGetValue(classSelection, out var choices)
            || choices is not { Count: 1 } || choices[0] != active[0].ClassElementId)
        {
            return null;
        }

        return new(advancement.Entries, Sum(advancement.Entries, complete: true)!.Value);
    }

    // `complete` must be independently established by the caller; unknown is not
    // an empty class list. This pure calculation does not enable multiclass facts.
    internal static int? Sum(IReadOnlyList<FighterAdvancementFacts.ClassEntry> entries, bool complete)
    {
        if (!complete)
        {
            return null;
        }
        if (entries.Any(entry => entry is null || entry.ClassLevel is < 1 or > 20)
            || entries.Select(entry => entry.EntryId).Distinct(StringComparer.Ordinal).Count() != entries.Count)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D class level context is invalid.");
        }
        var active = entries.Where(entry => entry.Active).ToArray();
        if (active.Length == 0)
        {
            return null;
        }
        var total = active.Sum(entry => (long)entry.ClassLevel);
        if (total is < 1 or > 20)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D class level context is invalid.");
        }
        return (int)total;
    }
}
