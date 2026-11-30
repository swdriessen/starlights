using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterQualifiedNumericEditTests
{
    [TestMethod]
    public void QualifiedNumericIntentIsOccurrenceBoundAndSurvivesReductionAndReplacement()
    {
        var (pack, lifecycle, levelFour, entry, selection, qualification) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string con = "srd521:ability:constitution";
        const string str = "srd521:ability:strength";
        var original = lifecycle.SetQualifiedAbilityIncrease(levelFour, selection, asi, "ability-increase",
            [new(con, 2)], qualification, Parent(lifecycle, levelFour, asi));
        original.AbilityIncreases.Should().ContainSingle()
            .Which.Increases.Should().Equal(new FighterAdvancementFacts.AbilityIncrease(con, 2));
        levelFour.AbilityIncreases.Should().BeEmpty();
        Action staleParent = () => lifecycle.SetQualifiedAbilityIncrease(original, selection, asi, "ability-increase",
            [new(con, 2)], qualification, Parent(lifecycle, levelFour, asi));
        staleParent.Should().Throw<ArgumentException>();
        var edited = lifecycle.SetQualifiedAbilityIncrease(original, selection, asi, "ability-increase",
            [new(str, 1), new(con, 1)], qualification, Parent(lifecycle, original, asi));
        edited.AbilityIncreases.Should().ContainSingle()
            .Which.Increases.Should().Equal(new FighterAdvancementFacts.AbilityIncrease(str, 1),
                new FighterAdvancementFacts.AbilityIncrease(con, 1));
        var reduced = lifecycle.SetFighterLevel(edited, entry, 3, [], null);
        reduced.AbilityIncreases.Should().BeEquivalentTo(edited.AbilityIncreases);
        Action inactive = () => lifecycle.SetQualifiedAbilityIncrease(reduced, selection, asi, "ability-increase",
            [new(con, 2)], qualification, lifecycle.RevalidateClassChoices(reduced).Single());
        inactive.Should().Throw<ArgumentException>();
        var restored = lifecycle.SetFighterLevel(reduced, entry, 4, [], null);
        restored.AbilityIncreases.Should().BeEquivalentTo(edited.AbilityIncreases);

        const string grappler = "srd521:general-feat:grappler";
        var changedParent = new FighterAdvancementFacts(2, restored.Entries,
            [new(entry, ["srd521:class:fighter", "class-level:4"], "advancement", [grappler])],
            restored.HitPointGains, restored.AbilityIncreases);
        var grapplerQualification = FighterFeatQualification.Evaluate(grappler,
            pack.Elements[grappler].Property<FeatDefinitionProperty>()!, "any", 4,
            new Dictionary<string, int?> { [str] = 13 }, new Dictionary<string, bool?>(), []);
        var replaced = lifecycle.SetQualifiedAbilityIncrease(changedParent, selection, grappler, "ability-increase",
            [new(str, 1)], grapplerQualification, Parent(lifecycle, changedParent, grappler));
        replaced.AbilityIncreases.Should().HaveCount(2);
        replaced.AbilityIncreases.Should().Contain(item => item.FeatElementId == asi
            && item.Increases.SequenceEqual(edited.AbilityIncreases![0].Increases));
        replaced.AbilityIncreases.Should().Contain(item => item.FeatElementId == grappler);
        var returnedParent = new FighterAdvancementFacts(2, replaced.Entries, restored.ClassChoices,
            replaced.HitPointGains, replaced.AbilityIncreases);
        var reedited = lifecycle.SetQualifiedAbilityIncrease(returnedParent, selection, asi, "ability-increase",
            [new(con, 2)], qualification, Parent(lifecycle, returnedParent, asi));
        reedited.AbilityIncreases!.Select(item => item.FeatElementId).Should().Equal(asi, grappler);
        reedited.AbilityIncreases![1].Should().BeEquivalentTo(replaced.AbilityIncreases![1]);
    }

    [TestMethod]
    public void NumericEditRejectsForgedOrUnqualifiedInputWithoutMutatingFacts()
    {
        var (_, lifecycle, facts, _, selection, qualification) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string con = "srd521:ability:constitution";
        var parent = Parent(lifecycle, facts, asi);
        Action[] invalid =
        [
            () => lifecycle.SetQualifiedAbilityIncrease(facts, "forged", asi, "ability-increase", [new(con, 2)], qualification, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, "forged", "ability-increase", [new(con, 2)], qualification, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "forged", [new(con, 2)], qualification, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new("forged", 2)], qualification, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new(con, 1)], qualification, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new(con, 1), new(con, 1)], qualification, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new(con, 2)],
                new(asi, "any", 4, FeatPrerequisiteEvaluator.State.Unresolved,
                    [new(FeatPrerequisiteEvaluator.State.Unresolved, "dependency")]), parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new(con, 2)],
                qualification with { CandidateId = "forged" }, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new(con, 2)],
                qualification with { CharacterLevel = 5 }, parent),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new(con, 2)],
                qualification, parent with { ContributingAnswerIds = [] }),
            () => lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase", [new(con, 2)],
                qualification, lifecycle.RevalidateClassChoices(facts).Single())
        ];
        foreach (var action in invalid)
        {
            action.Should().Throw<ArgumentException>();
        }
        facts.AbilityIncreases.Should().BeEmpty();
    }

    [TestMethod]
    public void OverCapacityParentSuppressesNumericIntentUntilCapacityIsRestored()
    {
        var (_, lifecycle, facts, entry, selection, qualification) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string grappler = "srd521:general-feat:grappler";
        const string con = "srd521:ability:constitution";
        var accepted = lifecycle.SetQualifiedAbilityIncrease(facts, selection, asi, "ability-increase",
            [new(con, 2)], qualification, Parent(lifecycle, facts, asi));
        var choice = accepted.ClassChoices.Single();
        var overCapacity = new FighterAdvancementFacts(2, accepted.Entries,
            [choice with { Answers = [asi, grappler] }], accepted.HitPointGains, accepted.AbilityIncreases);
        var suppressed = lifecycle.RevalidateClassChoices(overCapacity).Single();
        suppressed.State.Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Invalid);
        suppressed.Capacity!.ExcessCount.Should().Be(1);
        suppressed.ContributingAnswerIds.Should().BeEmpty();
        suppressed.Reasons.Should().Contain(reason => reason.Contains("exceed", StringComparison.Ordinal));
        Action edit = () => lifecycle.SetQualifiedAbilityIncrease(overCapacity, selection, asi, "ability-increase",
            [new(con, 2)], qualification, suppressed);
        edit.Should().Throw<ArgumentException>();
        overCapacity.AbilityIncreases.Should().BeEquivalentTo(accepted.AbilityIncreases);
        var dormant = lifecycle.SetFighterLevel(overCapacity, entry, 3, [], null);
        lifecycle.RevalidateClassChoices(dormant).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);
        dormant.AbilityIncreases.Should().BeEquivalentTo(accepted.AbilityIncreases);
        var activeAgain = lifecycle.SetFighterLevel(dormant, entry, 4, [], null);
        var capacityRestored = new FighterAdvancementFacts(2, activeAgain.Entries, [choice],
            activeAgain.HitPointGains, activeAgain.AbilityIncreases);
        lifecycle.RevalidateClassChoices(capacityRestored).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Unverified);
        var revalidated = lifecycle.SetQualifiedAbilityIncrease(capacityRestored, selection, asi, "ability-increase",
            [new(con, 2)], qualification, Parent(lifecycle, capacityRestored, asi));
        revalidated.AbilityIncreases.Should().BeEquivalentTo(accepted.AbilityIncreases);
    }

    private static FighterAdvancementLifecycle.ClassChoiceProjection Parent(
        FighterAdvancementLifecycle lifecycle, FighterAdvancementFacts facts, string feat)
    {
        var structural = lifecycle.RevalidateClassChoices(facts).Single();
        var state = FighterAdvancementLifecycle.ClassChoiceState.Active;
        var contributing = FighterAdvancementLifecycle.ProjectContributingAnswerIds(
            state, structural.Capacity, structural.Choice.Answers, [feat]);
        return structural with { State = state, ContributingAnswerIds = contributing };
    }

    private static (ContentPack Pack, FighterAdvancementLifecycle Lifecycle, FighterAdvancementFacts Facts,
        string Entry, string Selection, FighterFeatQualification.Result Qualification) Fixture()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var lifecycle = new FighterAdvancementLifecycle(pack,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var id = Guid.NewGuid();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.EmptySuccessor, id,
            "srd521:character:default/class", null);
        var level = lifecycle.SetFighterLevel(started, id.ToString("D"), 4,
            Enumerable.Range(2, 3).Select(value => new FighterAdvancementLifecycle.FixedGainIntent(
                value, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray(), null);
        string[] path = ["srd521:class:fighter", "class-level:4"];
        const string asi = "srd521:general-feat:ability-score-improvement";
        var facts = new FighterAdvancementFacts(2, level.Entries,
            [new(id.ToString("D"), path, "advancement", [asi])], level.HitPointGains, []);
        var qualification = FighterFeatQualification.Evaluate(asi, pack.Elements[asi].Property<FeatDefinitionProperty>()!,
            "any", 4, new Dictionary<string, int?>(), new Dictionary<string, bool?>(), []);
        return (pack, lifecycle, facts, id.ToString("D"), FighterChoiceIdentity.Selection(id, path, "advancement"), qualification);
    }
}
