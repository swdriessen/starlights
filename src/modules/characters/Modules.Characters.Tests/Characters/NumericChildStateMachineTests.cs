using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;
using static Starlights.RuleSets.DND5E5.Building.NumericChildStateMachine;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class NumericChildStateMachineTests
{
    private const string _asi = "srd521:general-feat:ability-score-improvement";
    private const string _grappler = "srd521:general-feat:grappler";

    [TestMethod]
    public void ContributingParentAllowsMissingValidAndCorrectableInvalidChild()
    {
        var parent = Parent(FighterAdvancementLifecycle.ClassChoiceState.Active, [_asi], [_asi]);
        var missing = Assess(parent, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
            false, IntentValidity.Valid, Processing.Ready, false)!;
        missing.State.Should().Be(State.Missing);
        missing.Availability.Should().Be(Availability.Available);
        missing.Reason.Should().NotBeNullOrWhiteSpace();
        missing.AllowResolvedAmounts.Should().BeFalse();
        var valid = Assess(parent, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
            true, IntentValidity.Valid, Processing.Ready, true)!;
        valid.State.Should().Be(State.Valid);
        valid.Availability.Should().Be(Availability.Available);
        valid.Reason.Should().BeNull();
        valid.AllowResolvedAmounts.Should().BeTrue();
        var invalid = Assess(parent, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
            true, IntentValidity.Invalid, Processing.Ready, false)!;
        invalid.State.Should().Be(State.Invalid);
        invalid.Availability.Should().Be(Availability.Available);
        invalid.AllowResolvedAmounts.Should().BeFalse();
    }

    [TestMethod]
    public void EligibleOverCapacityOrNoncontributingParentNeverAllowsAmounts()
    {
        var overCapacity = Parent(FighterAdvancementLifecycle.ClassChoiceState.Active, [_asi, _grappler], [_asi, _grappler]);
        foreach (var hasIntent in new[] { false, true })
        {
            var result = Assess(overCapacity, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
                hasIntent, IntentValidity.Valid, Processing.Ready, true)!;
            result.State.Should().Be(State.Invalid);
            result.Availability.Should().Be(Availability.Unavailable);
            result.AllowResolvedAmounts.Should().BeFalse();
        }

        var notContributing = Parent(FighterAdvancementLifecycle.ClassChoiceState.Active, [_asi], []);
        var suppressed = Assess(notContributing, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
            true, IntentValidity.Valid, Processing.Ready, true)!;
        suppressed.State.Should().Be(State.Invalid);
        suppressed.AllowResolvedAmounts.Should().BeFalse();

        foreach (var processing in new[] { Processing.Pending, Processing.Ready, Processing.Failed })
        {
            foreach (var support in new[] { Support.Supported, Support.Unsupported, Support.Unresolved })
            {
                var knownSuppressed = Assess(notContributing, _asi, FeatPrerequisiteEvaluator.State.Eligible, support,
                    true, IntentValidity.Valid, processing, true)!;
                knownSuppressed.State.Should().Be(State.Invalid);
                knownSuppressed.Availability.Should().Be(Availability.Unavailable);
                knownSuppressed.AllowResolvedAmounts.Should().BeFalse();
            }
        }

        var restored = Parent(FighterAdvancementLifecycle.ClassChoiceState.Active, [_asi], [_asi]);
        Assess(restored, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
            true, IntentValidity.Valid, Processing.Ready, true)!.State.Should().Be(State.Valid);
    }

    [TestMethod]
    public void DormantReplacedAndAbsentParentsPreserveOnlyExistingIntent()
    {
        var dormant = Parent(FighterAdvancementLifecycle.ClassChoiceState.Dormant, [_asi], []);
        var replaced = Parent(FighterAdvancementLifecycle.ClassChoiceState.Active, [_grappler], [_grappler]);
        foreach (var parent in new FighterAdvancementLifecycle.ClassChoiceProjection?[] { null, dormant, replaced })
        {
            Assess(parent, _asi, null, Support.Unresolved, false, IntentValidity.Unresolved, Processing.Pending, false)
                .Should().BeNull();
            var retained = Assess(parent, _asi, null, Support.Unresolved, true, IntentValidity.Unresolved, Processing.Pending, false)!;
            retained.State.Should().Be(State.Inactive);
            retained.Availability.Should().Be(Availability.Unavailable);
            retained.AllowResolvedAmounts.Should().BeFalse();
        }
    }

    [TestMethod]
    public void KnownInvalidOrUnsupportedParentsAndUnknownProcessingFailClosed()
    {
        var active = Parent(FighterAdvancementLifecycle.ClassChoiceState.Active, [_asi], [_asi]);
        var unverified = Parent(FighterAdvancementLifecycle.ClassChoiceState.Unverified, [_asi], []);
        var invalid = Parent(FighterAdvancementLifecycle.ClassChoiceState.Invalid, [_asi], []);
        foreach (var hasIntent in new[] { false, true })
        {
            var knownInvalid = Assess(invalid, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
                hasIntent, IntentValidity.Valid, Processing.Pending, true)!;
            knownInvalid.State.Should().Be(State.Invalid);
            knownInvalid.Availability.Should().Be(Availability.Unavailable);
            knownInvalid.AllowResolvedAmounts.Should().BeFalse();
            var unsupported = Assess(active, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Unsupported,
                hasIntent, IntentValidity.Valid, Processing.Ready, true)!;
            unsupported.State.Should().Be(State.Unresolved);
            unsupported.Availability.Should().Be(Availability.Unavailable);
            unsupported.AllowResolvedAmounts.Should().BeFalse();
            foreach (var processing in new[] { Processing.Pending, Processing.Failed })
            {
                foreach (var support in new[] { Support.Supported, Support.Unsupported, Support.Unresolved })
                {
                    var incomplete = Assess(active, _asi, FeatPrerequisiteEvaluator.State.Eligible, support,
                        hasIntent, IntentValidity.Valid, processing, true)!;
                    incomplete.State.Should().Be(State.Unresolved);
                    incomplete.Availability.Should().Be(Availability.Unresolved);
                    incomplete.AllowResolvedAmounts.Should().BeFalse();
                }
            }
            var unknown = Assess(unverified, _asi, FeatPrerequisiteEvaluator.State.Unresolved, Support.Supported,
                hasIntent, IntentValidity.Valid, Processing.Ready, true)!;
            unknown.State.Should().Be(State.Unresolved);
            unknown.Availability.Should().Be(Availability.Unresolved);
            unknown.AllowResolvedAmounts.Should().BeFalse();
        }

        var partial = Assess(active, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
            true, IntentValidity.Valid, Processing.Ready, false)!;
        partial.State.Should().Be(State.Unresolved);
        partial.Availability.Should().Be(Availability.Unresolved);
        partial.AllowResolvedAmounts.Should().BeTrue();
        var unknownIntent = Assess(active, _asi, FeatPrerequisiteEvaluator.State.Eligible, Support.Supported,
            true, IntentValidity.Unresolved, Processing.Ready, false)!;
        unknownIntent.AllowResolvedAmounts.Should().BeFalse();
    }

    private static FighterAdvancementLifecycle.ClassChoiceProjection Parent(
        FighterAdvancementLifecycle.ClassChoiceState state, string[] answers, string[] qualified)
    {
        var choice = new FighterAdvancementFacts.ClassChoice(
            "11111111-1111-4111-8111-111111111111",
            ["srd521:class:fighter", "class-level:4"], "advancement", answers);
        var capacity = FighterAdvancementLifecycle.ProjectSelectionCapacity(1, answers.Length);
        var contributing = FighterAdvancementLifecycle.ProjectContributingAnswerIds(state, capacity, answers, qualified);
        return new(choice, state, [], capacity, contributing);
    }
}
