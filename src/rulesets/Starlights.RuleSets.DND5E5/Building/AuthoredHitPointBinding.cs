using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Computation;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Constructs applied evidence only from the actual traversal and the exact pin.
internal static class AuthoredHitPointBinding
{
    internal static HitPointProgressionContext? TryCreate(ContentPack pack, CharacterContentBinding pin,
        BuildOccurrenceGraph graph, AuthoredAdvancementFacts facts, string path)
    {
        if (pack.PackId != pin.PackId || pack.Version != pin.PackVersion
            || !graph.OccurrenceKeys.TryGetValue(path, out var origin)
            || origin.Kind != OccurrenceKind.Grant
            || origin.Parent is not { Kind: OccurrenceKind.Entry } anchor
            || anchor.Parent is not { Kind: OccurrenceKind.SelectionAnswer } owner
            || !Guid.TryParseExact(anchor.First, "D", out var entryId)
            || facts.Entries.SingleOrDefault(entry => entry.Active && entry.EntryId == entryId) is not { } entry
            || owner.Second != entry.ClassElementId
            || !graph.DecisionOrigins.TryGetValue(entry.SelectionId, out var decision)
            || owner != OccurrenceKey.Answer(decision.Owner, decision.LocalId, entry.ClassElementId)
            || !graph.Keys.Contains(owner) || !graph.Keys.Contains(anchor) || !graph.Keys.Contains(origin)
            || !pack.Elements.TryGetValue(entry.ClassElementId, out var classElement)
            || classElement.Type != "class"
            || classElement.GetComponent<ProgressionComponent>()?.Declaration is not { } declaration
            || !pack.Elements.TryGetValue(origin.Second!, out var mechanicElement)
            || mechanicElement.Property<HitPointGainComponent>() is not { } mechanic
            || classElement.Rules.SingleOrDefault(rule => rule.Id == origin.First) is not { Kind: "grant" } grant
            || grant.Target != mechanicElement.Id
            || !AuthoredHitPointGrantShape.IsCompatible(declaration, mechanic)
            || classElement.Rules.Count(rule => rule.Kind == "grant"
                && pack.Elements[rule.Target!].Property<HitPointGainComponent>() is not null) != 1)
        {
            return null;
        }

        var bindings = graph.Occurrences.Where(item => item.Element.GetComponent<ProgressionComponent>() is not null)
            .Select(item => new ProgressionBinding(graph.OccurrenceKeys[item.Path],
                item.Element.GetComponent<ProgressionComponent>()!.Declaration,
                graph.OccurrenceKeys[item.Path] == owner ? entry.Level : null)).ToArray();
        var resolved = CharacterProgressionResolver.Resolve(origin, mechanic.Progression, graph.Keys, bindings);
        if (resolved.State != ProgressionResolutionState.Resolved || resolved.OwnerOccurrence != owner
            || resolved.Level != entry.Level)
        {
            return null;
        }
        var root = owner;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }
        if (root.Kind != OccurrenceKind.Root || root.First != pin.CharacterElementId)
        {
            return null;
        }
        return new HitPointProgressionContext(origin, owner, anchor, declaration, entry.Level, pin, mechanic);
    }
}
