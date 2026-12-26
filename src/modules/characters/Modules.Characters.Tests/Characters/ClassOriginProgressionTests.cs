using AwesomeAssertions;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ClassOriginProgressionTests
{
    [TestMethod]
    public void ClosestClassWithoutItsOwnProgressionIsNotSkipped()
    {
        var root = OccurrenceKey.Root("character");
        var outer = OccurrenceKey.Answer(root, "first", "class");
        var inner = OccurrenceKey.Answer(outer, "second", "class");
        var grant = OccurrenceKey.Grant(inner, "benefit", "feature");
        var graph = new HashSet<OccurrenceKey> { root, outer, inner, grant };
        var classes = new HashSet<OccurrenceKey> { outer, inner };
        var declaration = new ProgressionDeclaration("rank", 1, 20);
        ProgressionBinding[] bindings = [new(outer, declaration, 8)];

        var missing = ClassOriginProgression.Resolve(grant, "rank", graph, classes, bindings);
        missing.State.Should().Be(ProgressionResolutionState.Unresolved);
        var resolved = ClassOriginProgression.Resolve(grant, "rank", graph, classes,
            [.. bindings, new(inner, declaration, 3)]);
        resolved.State.Should().Be(ProgressionResolutionState.Resolved);
        resolved.OwnerOccurrence.Should().Be(inner);
        resolved.Level.Should().Be(3);
        ClassOriginProgression.Resolve(grant, "rank", graph, classes,
            [new(inner, declaration, 3), new(inner, declaration, 4)]).State
            .Should().Be(ProgressionResolutionState.Invalid);
        ClassOriginProgression.Resolve(grant, "rank", graph.Where(key => key != inner).ToHashSet(), classes,
            [new(inner, declaration, 3)]).State.Should().Be(ProgressionResolutionState.Unresolved);
    }
}
