using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterClassQualificationTests
{
    [TestMethod]
    public void LiveClassOpportunitiesAcceptImplementedAsiAndRetainItsIntent()
    {
        var (character, rules, provider, entry, selectionId) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        var view = rules.View(character.Build!.Composition);
        var selection = view.Selections.Single(item => item.Id == selectionId);
        selection.CandidateResults.Should().Contain(candidate => candidate.Element.Id == asi
            && candidate.Eligibility.State == EligibilityState.Eligible);
        selection.Answers.Should().BeEmpty();
        character.RecordChoice(rules, selectionId, [asi], TestEditAcceptance.Candidate, provider);

        var original = (CharacterComposition)character.Build.Composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        string[] path = ["srd521:class:fighter", "class-level:4"];
        var withAnswer = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), path, "advancement", [asi])], advancement.HitPointGains,
            [new(entry.ToString("D"), path, "advancement", asi, "ability-increase",
                [new("srd521:ability:constitution", 2)])]);
        var changed = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, withAnswer));
        var selected = rules.View(changed);
        selected.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == selectionId
            && answer.AnswerId == asi && answer.State == AnswerState.Active);
        var lowered = provider.Apply(changed, new FighterLevelCommand(entry, 3, []));
        rules.View(lowered).RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == selectionId
            && answer.AnswerId == asi && answer.State == AnswerState.Dormant);
        var restored = provider.Apply(lowered, new FighterLevelCommand(entry, 4, []));
        rules.View(restored).RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == selectionId
            && answer.AnswerId == asi && answer.State == AnswerState.Active);
        BuildRules.Facts(restored).Advancement!.AbilityIncreases.Should().BeEquivalentTo(withAnswer.AbilityIncreases);
    }

    [TestMethod]
    public void ActualOpportunityQualifiesWithoutItsOwnNumericChildOrReplacedAnswer()
    {
        var (character, rules, provider, entry, selection) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string grappler = "srd521:general-feat:grappler";
        const string strength = "srd521:ability:strength";
        var composition = character.Build!.Composition;
        var asiResult = rules.QualifyClassAdvancementCandidate(composition, selection, asi)!;
        asiResult.State.Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
        asiResult.CharacterLevel.Should().Be(4);
        rules.QualifyClassAdvancementCandidate(composition, selection, grappler)!.State
            .Should().Be(FeatPrerequisiteEvaluator.State.Unmet);

        var original = (CharacterComposition)composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        string[] path = ["srd521:class:fighter", "class-level:4"];
        var retained = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), path, "advancement", [grappler])], advancement.HitPointGains,
            [new(entry.ToString("D"), path, "advancement", grappler, "ability-increase", [new(strength, 1)])]);
        var changed = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, retained));
        rules.Validate(changed);
        rules.QualifyClassAdvancementCandidate(changed, selection, grappler)!.State
            .Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        rules.QualifyClassAdvancementCandidate(changed, selection, asi)!.State
            .Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
        retained.AbilityIncreases.Should().ContainSingle();

        var reduced = provider.Apply(changed, new FighterLevelCommand(entry, 3, []));
        rules.QualifyClassAdvancementCandidate(reduced, selection, asi).Should().BeNull();
        var restored = provider.Apply(reduced, new FighterLevelCommand(entry, 4, []));
        rules.QualifyClassAdvancementCandidate(restored, selection, grappler)!.State
            .Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        rules.QualifyClassAdvancementCandidate(restored, "forged", asi).Should().BeNull();
        rules.QualifyClassAdvancementCandidate(restored, selection, "forged").Should().BeNull();
    }

    [TestMethod]
    public void OtherMissingNumericOccurrenceDoesNotInventAnAbilityIncrease()
    {
        var (character, rules, provider, entry, selection) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string grappler = "srd521:general-feat:grappler";
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entry, 6,
                [new(5, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                 new(6, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var original = (CharacterComposition)character.Build!.Composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        string[] otherPath = ["srd521:class:fighter", "class-level:6"];
        var retained = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), otherPath, "advancement", [asi])], advancement.HitPointGains, []);
        var changed = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, retained));
        rules.QualifyClassAdvancementCandidate(changed, selection, grappler)!.State
            .Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        rules.QualifyClassAdvancementCandidate(changed, selection, asi)!.State
            .Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
    }

    [TestMethod]
    public void CandidateRepeatabilityUsesOtherActuallyAcquiredFeatOccurrences()
    {
        var (character, rules, provider, _, selection) = Fixture();
        const string human = "srd521:species:human";
        const string alert = "srd521:origin-feat:alert";
        character.RecordChoice(rules, "srd521:character:default/species", [human], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, $"srd521:character:default/species/{human}/versatile", [alert], TestEditAcceptance.Candidate, provider);
        var qualification = rules.QualifyClassAdvancementCandidate(character.Build!.Composition, selection, alert)!;
        qualification.State.Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        qualification.Reasons.Should().Contain(reason => reason.Code == "feat.repeatability-unmet");
        rules.QualifyClassAdvancementCandidate(character.Build.Composition, selection, "srd521:origin-feat:skilled")!
            .State.Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
    }

    [TestMethod]
    public void ActualOverCapacityParentSuppressesAnIndependentlyEligibleRetainedChild()
    {
        var (character, rules, provider, entry, selection) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string grappler = "srd521:general-feat:grappler";
        var original = (CharacterComposition)character.Build!.Composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        string[] path = ["srd521:class:fighter", "class-level:4"];
        var overCapacity = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), path, "advancement", [asi, grappler])], advancement.HitPointGains,
            [new(entry.ToString("D"), path, "advancement", asi, "ability-increase",
                [new("srd521:ability:constitution", 2)])]);
        var changed = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, overCapacity));
        var qualification = rules.QualifyClassAdvancementCandidate(changed, selection, asi)!;
        qualification.State.Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
        var lifecycle = new FighterAdvancementLifecycle(
            LoadSuccessor(), rules.Element("srd521:class:fighter").Property<FighterAdvancementProperty>()!);
        var parent = lifecycle.RevalidateClassChoices(overCapacity).Single();
        parent.State.Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Invalid);
        parent.ContributingAnswerIds.Should().BeEmpty();
        var suppressed = NumericChildStateMachine.Assess(parent, asi, qualification.State,
            NumericChildStateMachine.Support.Supported, true, NumericChildStateMachine.IntentValidity.Valid,
            NumericChildStateMachine.Processing.Ready, true)!;
        suppressed.State.Should().Be(NumericChildStateMachine.State.Invalid);
        suppressed.Availability.Should().Be(NumericChildStateMachine.Availability.Unavailable);
        suppressed.AllowResolvedAmounts.Should().BeFalse();
        var lowered = provider.Apply(changed, new FighterLevelCommand(entry, 3, []));
        var loweredFacts = BuildRules.Facts(lowered).Advancement!;
        var dormant = NumericChildStateMachine.Assess(lifecycle.RevalidateClassChoices(loweredFacts).Single(),
            asi, null, NumericChildStateMachine.Support.Unresolved, true,
            NumericChildStateMachine.IntentValidity.Unresolved, NumericChildStateMachine.Processing.Ready, false)!;
        dormant.State.Should().Be(NumericChildStateMachine.State.Inactive);
        loweredFacts.AbilityIncreases.Should().BeEquivalentTo(overCapacity.AbilityIncreases);
    }

    [TestMethod]
    public void RepeatedAsiAppliesInLevelOrderAndSuppressesAtTheCap()
    {
        var (character, rules, provider, entry, first) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string strength = "srd521:ability:strength";
        character.AssignAbilityScores(rules, new Dictionary<string, int>
        {
            ["strength"] = 16, ["dexterity"] = 12, ["constitution"] = 10
        }, TestEditAcceptance.Candidate, provider);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 8,
            Enumerable.Range(5, 4).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()), TestEditAcceptance.Candidate, provider);
        foreach (var level in new[] { 4, 6, 8 })
        {
            var selection = level == 4 ? first : FighterChoiceIdentity.Selection(entry,
                ["srd521:class:fighter", $"class-level:{level}"], "advancement");
            character.RecordChoice(rules, selection, [asi], TestEditAcceptance.Candidate, provider);
            character.ApplyCompositionEdit(rules, provider,
                new FighterAbilityIncreaseCommand(selection, asi, "ability-increase", [new(strength, 2)]), TestEditAcceptance.Candidate, provider);
        }
        var view = rules.View(character.Build!.Composition);
        view.Abilities.Single(ability => ability.Id == "strength").Score.Should().Be(20);
        view.FeatAbilityContributions.Select(item => (item.Applied, item.Suppressed))
            .Should().Equal((2, 0), (2, 0), (0, 2));
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 4, []), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Abilities.Single(ability => ability.Id == "strength").Score.Should().Be(18);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 8, []), TestEditAcceptance.Candidate, provider);
        view = rules.View(character.Build.Composition);
        view.Abilities.Single(ability => ability.Id == "strength").Score.Should().Be(20);
        view.FeatAbilityContributions.Select(item => (item.Applied, item.Suppressed))
            .Should().Equal((2, 0), (2, 0), (0, 2));
    }

    [TestMethod]
    public void SplitAsiCalculatesBothAbilitiesAndRejectsDuplicateTargets()
    {
        var (character, rules, provider, _, selection) = Fixture();
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string strength = "srd521:ability:strength";
        const string dexterity = "srd521:ability:dexterity";
        character.RecordChoice(rules, selection, [asi], TestEditAcceptance.Candidate, provider);
        Action duplicate = () => provider.Apply(character.Build!.Composition,
            new FighterAbilityIncreaseCommand(selection, asi, "ability-increase",
                [new(strength, 1), new(strength, 1)]));
        duplicate.Should().Throw<FighterNumericEditException>().Which.Kind
            .Should().Be(FighterNumericEditException.FailureKind.InvalidInput);
        character.ApplyCompositionEdit(rules, provider,
            new FighterAbilityIncreaseCommand(selection, asi, "ability-increase",
                [new(strength, 1), new(dexterity, 1)]), TestEditAcceptance.Candidate, provider);
        var view = rules.View(character.Build!.Composition);
        view.Abilities.Single(ability => ability.Id == "strength").Score.Should().Be(13);
        view.Abilities.Single(ability => ability.Id == "dexterity").Score.Should().Be(13);
        view.FeatAbilityContributions.Should().HaveCount(2)
            .And.OnlyContain(item => item.Applied == 1 && item.Suppressed == 0);
    }

    private static ContentPack LoadSuccessor()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        return interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
    }

    private static (Character Character, BuildRules Rules, CharacterAdvancementCapabilityProvider Provider,
        Guid Entry, string Selection) Fixture()
    {
        var pack = LoadSuccessor();
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules,
            new Dictionary<string, int> { ["strength"] = 12, ["dexterity"] = 12, ["constitution"] = 10 }, TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entry = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 4,
            Enumerable.Range(2, 3).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()), TestEditAcceptance.Candidate, provider);
        return (character, rules, provider, entry,
            FighterChoiceIdentity.Selection(entry, ["srd521:class:fighter", "class-level:4"], "advancement"));
    }
}
