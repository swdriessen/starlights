using AwesomeAssertions;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.RuleSets.Core.Tests.Progression;

[TestClass]
public sealed class ProgressionResolverTests
{
    [TestMethod]
    public void RepeatedAndNestedOccurrencesResolveTheirOwnNearestProgression()
    {
        var root = OccurrenceKey.Root("character");
        var first = OccurrenceKey.Answer(root, "origin", "same");
        var second = OccurrenceKey.Answer(root, "other-origin", "same");
        var nested = OccurrenceKey.Grant(first, "nested", "same");
        var leaf = OccurrenceKey.Answer(nested, "choice", "answer");
        var declaration = new ProgressionDeclaration("rank", 1, 20);
        var occurrences = new HashSet<OccurrenceKey> { root, first, second, nested, leaf };
        ProgressionBinding[] bindings = [new(first, declaration, 4), new(second, declaration, 8), new(nested, declaration, 2)];

        ProgressionResolver.Resolve(leaf, "rank", occurrences, bindings).Level.Should().Be(2);
        ProgressionResolver.Resolve(second, "rank", occurrences, bindings).Level.Should().Be(8);
        first.Should().NotBe(second);
        OccurrenceKey.Grant(first, "nested", "same").Should().Be(nested);
        OccurrenceKey.AdapterGrant(first, "nested", "same").Should().NotBe(nested);
    }

    [TestMethod]
    public void MissingNearValueAndMissingParentDoNotFallBackToAncestor()
    {
        var root = OccurrenceKey.Root("character");
        var child = OccurrenceKey.Grant(root, "grant", "child");
        var leaf = OccurrenceKey.Answer(child, "selection", "answer");
        var declaration = new ProgressionDeclaration("rank", 1, 20);
        ProgressionBinding[] bindings = [new(root, declaration, 4), new(child, declaration, null)];

        var missingValue = ProgressionResolver.Resolve(leaf, "rank",
            new HashSet<OccurrenceKey> { root, child, leaf }, bindings);
        missingValue.State.Should().Be(ProgressionResolutionState.Unresolved);
        missingValue.OwnerOccurrence.Should().Be(child);
        var missingParent = ProgressionResolver.Resolve(leaf, "rank",
            new HashSet<OccurrenceKey> { root, leaf }, bindings);
        missingParent.State.Should().Be(ProgressionResolutionState.Unresolved);
        missingParent.OwnerOccurrence.Should().Be(child);
        var missingAboveOwner = ProgressionResolver.Resolve(child, "rank",
            new HashSet<OccurrenceKey> { child }, [new(child, declaration, 2)]);
        missingAboveOwner.State.Should().Be(ProgressionResolutionState.Unresolved);
        missingAboveOwner.OwnerOccurrence.Should().Be(root);
    }

    [TestMethod]
    public void DuplicateAndOutOfBoundsBindingsAreInvalid()
    {
        var root = OccurrenceKey.Root("character");
        var declaration = new ProgressionDeclaration("rank", 1, 20);
        var occurrences = new HashSet<OccurrenceKey> { root };

        ProgressionResolver.Resolve(root, "rank", occurrences,
            [new(root, declaration, 1), new(root, declaration, 2)]).State.Should().Be(ProgressionResolutionState.Invalid);
        ProgressionResolver.Resolve(root, "rank", occurrences,
            [new(root, declaration, 21)]).State.Should().Be(ProgressionResolutionState.Invalid);
        ProgressionResolver.Resolve(root, "other", occurrences,
            [new(root, declaration, 1)]).State.Should().Be(ProgressionResolutionState.Unresolved);
    }

    [TestMethod]
    public void CharacterLevelIsIndependentOfTheRequirementOrigin()
    {
        var root = OccurrenceKey.Root("character");
        var classOrigin = OccurrenceKey.Answer(root, "class", "class-answer");
        var backgroundOrigin = OccurrenceKey.Answer(root, "background", "background-answer");
        var graph = new HashSet<OccurrenceKey> { root, classOrigin, backgroundOrigin };
        var requirement = new LevelRequirement(new LevelSubject.CharacterLevel(), 4);
        LevelRequirementEvaluator.Evaluate(requirement, classOrigin, 4, graph, []).State
            .Should().Be(LevelRequirementState.Satisfied);
        LevelRequirementEvaluator.Evaluate(requirement, backgroundOrigin, 4, graph, []).State
            .Should().Be(LevelRequirementState.Satisfied);
        LevelRequirementEvaluator.Evaluate(requirement, classOrigin, null, graph, []).State
            .Should().Be(LevelRequirementState.Unresolved);
    }
}
