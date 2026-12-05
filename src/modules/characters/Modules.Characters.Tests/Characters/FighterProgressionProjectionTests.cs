using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterProgressionProjectionTests
{
    [TestMethod]
    public void ChampionStyleRequiresQualifiedParentAndCannotRepeatAnExistingArcheryFeat()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.2.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.2.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        const string baseStyle = "srd521:character:default/class/srd521:class:fighter/fighting-style";
        character.RecordChoice(rules, baseStyle, ["srd521:fighting-style:archery"], TestEditAcceptance.Candidate, provider);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 7,
            Enumerable.Range(2, 6).Select(value =>
                new FighterAdvancementLifecycle.FixedGainIntent(value, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()), TestEditAcceptance.Candidate, provider);
        var subclass = FighterChoiceIdentity.Selection(entryId, ["srd521:class:fighter", "class-level:3"], "subclass");
        var style = FighterChoiceIdentity.Selection(entryId,
            ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"], "fighting-style");
        rules.View(character.Build.Composition).Selections.Should().NotContain(item => item.Id == style);
        character.RecordChoice(rules, subclass, ["srd521:subclass:champion"], TestEditAcceptance.Candidate, provider);
        var candidate = rules.View(character.Build.Composition).Selections.Single(item => item.Id == style)
            .CandidateResults.Single(item => item.Element.Id == "srd521:fighting-style:archery");
        candidate.Eligibility.State.Should().Be(EligibilityState.Unmet);
        Action repeat = () => character.RecordChoice(rules, style, ["srd521:fighting-style:archery"], TestEditAcceptance.Candidate, provider);
        repeat.Should().Throw<ArgumentException>();
        character.RecordChoice(rules, baseStyle, ["srd521:fighting-style:defense"], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, style, ["srd521:fighting-style:archery"], TestEditAcceptance.Candidate, provider);
        var active = rules.View(character.Build.Composition);
        active.Selections.Single(item => item.Id == style).AnswerStatuses.Single().State.Should().Be(AnswerState.Active);
        var source = FighterChoiceIdentity.Answer(entryId,
            ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"],
            "fighting-style", "srd521:fighting-style:archery");
        active.Entries.Single(entry => entry.Name == "Archery").Sources.Should().Equal(source);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 6, []), TestEditAcceptance.Candidate, provider);
        var lowered = rules.View(character.Build.Composition);
        lowered.Entries.Should().NotContain(entry => entry.Name == "Archery");
        lowered.RetainedAnswers.Single(answer => answer.DecisionId == style).State.Should().Be(AnswerState.Dormant);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 7, []), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Entries.Single(entry => entry.Name == "Archery")
            .Sources.Should().Equal(source);
        character.RecordChoice(rules, style, ["srd521:fighting-style:great-weapon-fighting"], TestEditAcceptance.Candidate, provider);
        var greatWeapon = rules.View(character.Build.Composition);
        greatWeapon.Entries.Should().NotContain(entry => entry.Name == "Archery");
        var greatWeaponEntry = greatWeapon.Entries.Single(entry => entry.Name == "Great Weapon Fighting");
        greatWeaponEntry.Description.Should().Contain("two hands");
        var greatWeaponSource = FighterChoiceIdentity.Answer(entryId,
            ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"],
            "fighting-style", "srd521:fighting-style:great-weapon-fighting");
        greatWeaponEntry.Sources.Should().Equal(greatWeaponSource);
        var fourthLevel = FighterChoiceIdentity.Selection(entryId,
            ["srd521:class:fighter", "class-level:4"], "advancement");
        character.RecordChoice(rules, fourthLevel, ["srd521:origin-feat:savage-attacker"], TestEditAcceptance.Candidate, provider);
        var savage = rules.View(character.Build.Composition).Entries.Single(entry => entry.Name == "Savage Attacker");
        savage.Description.Should().Contain("Once per turn");
        var savageSource = FighterChoiceIdentity.Answer(entryId,
            ["srd521:class:fighter", "class-level:4"], "advancement", "srd521:origin-feat:savage-attacker");
        savage.Sources.Should().Equal(savageSource);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 3, []), TestEditAcceptance.Candidate, provider);
        var dormant = rules.View(character.Build.Composition);
        dormant.Entries.Should().NotContain(entry => entry.Name == "Great Weapon Fighting" || entry.Name == "Savage Attacker");
        dormant.RetainedAnswers.Single(answer => answer.DecisionId == style).State.Should().Be(AnswerState.Dormant);
        dormant.RetainedAnswers.Single(answer => answer.DecisionId == fourthLevel).State.Should().Be(AnswerState.Dormant);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 7, []), TestEditAcceptance.Candidate, provider);
        var restored = rules.View(character.Build.Composition);
        restored.Entries.Single(entry => entry.Name == "Great Weapon Fighting").Sources.Should().Equal(greatWeaponSource);
        restored.Entries.Single(entry => entry.Name == "Savage Attacker").Sources.Should().Equal(savageSource);

        var original = (CharacterComposition)character.Build.Composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        var excessChoices = advancement.ClassChoices.Select(choice => choice.DecisionId == "advancement"
            ? choice with { Answers = ["srd521:origin-feat:savage-attacker", "srd521:origin-feat:alert"] }
            : choice).ToArray();
        var excess = new FighterAdvancementFacts(2, advancement.Entries, excessChoices,
            advancement.HitPointGains, advancement.AbilityIncreases);
        var invalid = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, excess));
        var invalidView = rules.View(invalid);
        invalidView.Entries.Should().NotContain(entry => entry.Name == "Savage Attacker");
        invalidView.RetainedAnswers.Single(answer => answer.DecisionId == fourthLevel
            && answer.AnswerId == "srd521:origin-feat:savage-attacker").State.Should().Be(AnswerState.Invalid);
        invalidView.Entries.Single(entry => entry.Name == "Great Weapon Fighting").Sources.Should().Equal(greatWeaponSource);
        rules.View(original).Entries.Single(entry => entry.Name == "Savage Attacker").Sources.Should().Equal(savageSource);
    }

    [TestMethod]
    [DataRow(5, 44, 3, 2, 1, 0)]
    [DataRow(11, 92, 4, 3, 1, 1)]
    [DataRow(13, 108, 5, 3, 1, 2)]
    [DataRow(17, 140, 6, 3, 2, 3)]
    [DataRow(20, 164, 6, 4, 2, 3)]
    public void BuildViewProjectsPinnedThresholdCountsAndAcceptedGains(
        int level, int hitPoints, int proficiency, int attacks, int surge, int indomitable)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.2.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.2.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 14 }, TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, level,
            Enumerable.Range(2, level - 1).Select(value =>
                new FighterAdvancementLifecycle.FixedGainIntent(value, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()), TestEditAcceptance.Candidate, provider);

        var view = rules.View(character.Build.Composition);
        int? Value(string id) => view.Statistics.SingleOrDefault(value => value.Id == id)?.Value;
        Value("hit-points").Should().Be(hitPoints);
        Value("proficiency-bonus").Should().Be(proficiency);
        Value("fighter-attack-action-on-own-turn-attacks").Should().Be(attacks);
        Value("fighter-action-surge-uses").Should().Be(surge);
        Value("fighter-indomitable-uses").Should().Be(indomitable == 0 ? null : indomitable);
        view.Statistics.Single(value => value.Id == "fighter-attack-action-on-own-turn-attacks").Sources
            .Should().ContainSingle(source => source.EndsWith("/extraAttackCount", StringComparison.Ordinal));
        var saved = BuildRules.Facts(character.Build.Composition).Advancement!.HitPointGains.ToArray();
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 2, []), TestEditAcceptance.Candidate, provider);
        var reduced = rules.View(character.Build.Composition);
        reduced.Statistics.Should().NotContain(value => value.Id == "fighter-attack-action-on-own-turn-attacks"
            || value.Id == "fighter-indomitable-uses");
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, level, []), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Statistics.Single(value => value.Id == "hit-points")
            .Value.Should().Be(hitPoints);
        BuildRules.Facts(character.Build.Composition).Advancement!.HitPointGains.Should().Equal(saved);
    }

    [TestMethod]
    public void BuildEvaluationUsesAcceptedFixedGainsAndCurrentConstitutionWithoutInventingPendingValues()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entryId, 3,
                [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                 new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Statistics.Single(stat => stat.Id == "hit-points")
            .Value.Should().BeNull();
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 14 }, TestEditAcceptance.Candidate, provider);
        var accepted = BuildRules.Facts(character.Build.Composition).Advancement!.HitPointGains.ToArray();
        var maximum = rules.View(character.Build.Composition).Statistics.Single(stat => stat.Id == "hit-points");
        maximum.Value.Should().Be(28);
        maximum.Sources.Should().Equal(accepted.Select(gain => gain.GainId));
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 10 }, TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Statistics.Single(stat => stat.Id == "hit-points")
            .Value.Should().Be(22);
        BuildRules.Facts(character.Build.Composition).Advancement!.HitPointGains.Should().Equal(accepted);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 2, []), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Statistics.Single(stat => stat.Id == "hit-points")
            .Value.Should().Be(16);
        character.AssignAbilityScores(rules, new Dictionary<string, int>(), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Statistics.Single(stat => stat.Id == "hit-points")
            .Value.Should().BeNull();
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 10 }, TestEditAcceptance.Candidate, provider);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entryId, 4, [new(4, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var current = BuildRules.Facts(character.Build.Composition);
        var prior = current.Advancement!;
        var unverified = new FighterAdvancementFacts(2, prior.Entries,
            [new(entryId.ToString("D"), ["srd521:class:fighter", "class-level:4"], "advancement",
                ["srd521:general-feat:ability-score-improvement"])],
            prior.HitPointGains, []);
        var composition = new CharacterComposition(((CharacterComposition)character.Build.Composition).Build,
            new BuildFacts(current.Choices, current.Inputs, current.Receipts, current.ArmorId, current.WeaponId,
                current.AbilityGeneration, current.OptionOverrides, current.SourceIds, unverified));
        rules.View(composition).Statistics.Single(stat => stat.Id == "hit-points").Value.Should().Be(28);
        var increased = provider.Apply(composition,
            new FighterLevelCommand(entryId, 5, [new(5, FighterAdvancementFacts.HitPointGainMethod.Fixed)]));
        var newGain = BuildRules.Facts(increased).Advancement!.HitPointGains.Single(gain => gain.ClassLevel == 5);
        newGain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        newGain.ConstitutionModifierAtGain.Should().Be(0);
        newGain.AcceptedBase.Should().Be(6);
    }

    [TestMethod]
    public void BuildEvaluationAddsOnlyActiveAutomaticGrantsAndRestoresTheirStableSources()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        var masterySelectionId = FighterChoiceIdentity.Selection(entryId,
            ["srd521:character:default/class", "srd521:class:fighter"], "masteries");
        var levelOne = rules.View(character.Build.Composition);
        levelOne.Entries.Should().NotContain(entry => entry.Name == "Action Surge");
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entryId, 2, [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var levelTwo = rules.View(character.Build.Composition);
        var action = levelTwo.Entries.Should().ContainSingle(entry => entry.Name == "Action Surge").Subject;
        levelTwo.Entries.Should().ContainSingle(entry => entry.Name == "Tactical Mind");
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 1, []), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Entries.Should().NotContain(entry => entry.Name == "Action Surge");
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 2, []), TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Entries.Single(entry => entry.Name == "Action Surge")
            .Id.Should().Be(action.Id);

        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entryId, 5,
                [new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                 new(4, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                 new(5, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var levelFive = rules.View(character.Build.Composition);
        levelFive.Statistics.Single(stat => stat.Id == "level").Value.Should().Be(5);
        levelFive.Statistics.Single(stat => stat.Id == "proficiency-bonus").Value.Should().Be(3);
        levelFive.Statistics.Single(stat => stat.Id == "second-wind-uses").Value.Should().Be(3);
        levelFive.Selections.Single(selection => selection.Id == masterySelectionId)
            .Count.Should().Be(4);
        levelFive.Entries.Should().ContainSingle(entry => entry.Name == "Extra Attack");
        levelFive.Entries.Should().ContainSingle(entry => entry.Name == "Tactical Shift");
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 2, []), TestEditAcceptance.Candidate, provider);
        var reduced = rules.View(character.Build.Composition);
        reduced.Statistics.Single(stat => stat.Id == "level").Value.Should().Be(2);
        reduced.Statistics.Single(stat => stat.Id == "proficiency-bonus").Value.Should().Be(2);
        reduced.Statistics.Single(stat => stat.Id == "second-wind-uses").Value.Should().Be(2);
        reduced.Selections.Single(selection => selection.Id == masterySelectionId)
            .Count.Should().Be(3);
        reduced.Entries.Should().NotContain(entry => entry.Name == "Extra Attack");
    }

    [TestMethod]
    public void AutomaticProgressionFollowsPinnedLevelsAndReusesOriginalGrantOccurrence()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        lifecycle.ProjectFighterProgression(FighterAdvancementFacts.EmptySuccessor).Should().BeNull();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.EmptySuccessor, Guid.NewGuid(),
            "srd521:character:default/class", 0);
        var id = started.Entries.Single().EntryId;
        var twenty = lifecycle.SetFighterLevel(started, id, 20,
            Enumerable.Range(2, 19).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray(), 0);

        var highest = lifecycle.ProjectFighterProgression(twenty)!;
        highest.ClassLevel.Should().Be(20);
        highest.WeaponMasteryChoices.Should().Be(6);
        highest.SecondWindUses.Should().Be(4);
        highest.ActionSurgeUses.Should().Be(2);
        highest.ExtraAttackCount.Should().Be(4);
        highest.IndomitableUses.Should().Be(3);
        highest.Grants.Should().OnlyHaveUniqueItems(grant => grant.ElementId);
        highest.Grants.Should().ContainSingle(grant =>
            grant.ElementId == "srd521:feature:indomitable" && grant.GrantingClassLevel == 9);

        var two = lifecycle.SetFighterLevel(twenty, id, 2, [], 0);
        var reduced = lifecycle.ProjectFighterProgression(two)!;
        reduced.Grants.Select(grant => grant.ElementId).Should().BeEquivalentTo(
            "srd521:feature:action-surge", "srd521:feature:tactical-mind");
        reduced.ActionSurgeUses.Should().Be(1);
        reduced.ExtraAttackCount.Should().BeNull();
        reduced.IndomitableUses.Should().BeNull();

        var restored = lifecycle.SetFighterLevel(two, id, 20, [], 0);
        lifecycle.ProjectFighterProgression(restored).Should().BeEquivalentTo(highest);
        restored.HitPointGains.Select(gain => gain.GainId)
            .Should().Equal(twenty.HitPointGains.Select(gain => gain.GainId));
    }

    [TestMethod]
    [DataRow(1, 3, 2, null, null, null)]
    [DataRow(5, 4, 3, 1, 2, null)]
    [DataRow(10, 5, 4, 1, 2, 1)]
    [DataRow(13, 5, 4, 1, 3, 2)]
    [DataRow(17, 6, 4, 2, 3, 3)]
    [DataRow(20, 6, 4, 2, 4, 3)]
    public void CountsUseTheCurrentLevelDeclarationAndLatestPriorThreshold(
        int level, int mastery, int wind, int? surge, int? attacks, int? indomitable)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var started = lifecycle.StartFighter(FighterAdvancementFacts.EmptySuccessor, Guid.NewGuid(),
            "srd521:character:default/class", null);
        var advanced = lifecycle.SetFighterLevel(started, started.Entries.Single().EntryId, level,
            Enumerable.Range(2, level - 1).Select(value => new FighterAdvancementLifecycle.FixedGainIntent(
                value, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray(), null);
        var result = lifecycle.ProjectFighterProgression(advanced)!;
        result.WeaponMasteryChoices.Should().Be(mastery);
        result.SecondWindUses.Should().Be(wind);
        result.ActionSurgeUses.Should().Be(surge);
        result.ExtraAttackCount.Should().Be(attacks);
        result.IndomitableUses.Should().Be(indomitable);
    }
}
