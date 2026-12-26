using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class AuthoredFighterCompositionJourneyTests
{
    [TestMethod]
    public void SyntheticAuthoredNumericFeatRecalculatesAndSurvivesReopeningAndLevelChanges()
    {
        // arrange - test-only content and numeric facts; this is not an HTTP or browser journey.
        const string root = "srd521:character:authored-fighter";
        const string fighter = "srd521:class:fighter";
        const string feat = "srd521:general-feat:ability-score-improvement";
        const string featSelection = root + "/class/" + fighter + "/feat-4";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var source = JsonNode.Parse(stream)!;
        var featElement = source["elements"]!.AsArray().Single(element => (string?)element!["id"] == feat)!;
        featElement["properties"] = JsonNode.Parse("""
            [{"kind":"feat-definition","category":"general","repeatability":{"kind":"repeatable"},
              "prerequisite":{"kind":"character-level","minimum":4},
              "abilityIncrease":{"id":"ability-increase","maximum":20,
                "abilityIds":["srd521:ability:strength","srd521:ability:constitution"],
                "options":[{"count":1,"amount":2},{"count":2,"amount":1}]},
              "benefitsComplete":true,"effects":[]}]
            """);
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var pack = interpreter.Interpret(reader.Read(source.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version, root, "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key], [key.Content], [key.Content]));
        var mechanics = DndMechanicRegistry.CreateDefault();
        var rules = new BuildRules(pack, key.Content, policy, mechanics);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy, mechanics);
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Numeric Fighter",
            new CharacterBuild(policy, key.Content, rules.Initialize(key.Content)));
        long revision = 0;
        EditAcceptanceCandidate Next()
        {
            return EditAcceptanceCandidate.Create(Guid.NewGuid(), revision++);
        }
        Character RoundTrip(Character sourceCharacter)
        {
            var composition = policy.DeserializePersistedComposition(
                JsonSerializer.Serialize((CharacterComposition)sourceCharacter.Build!.Composition));
            provider.ValidatePersistedComposition(composition);
            return Character.Reconstitute(sourceCharacter.Id, owner, sourceCharacter.Name,
                new CharacterBuild(policy, key.Content, composition));
        }
        character.ChangeAbilityGeneration(rules, "physical-dice", false, Next(), provider);
        character = RoundTrip(character);
        character.AssignAbilityScores(rules, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 13, ["constitution"] = 15,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        }, Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, root + "/class", [fighter], Next(), provider);
        character = RoundTrip(character);
        var entry = BuildRules.Facts(character.Build!.Composition).AuthoredAdvancement!.Entries.Single().EntryId;
        character.ApplyCompositionEdit(rules, provider,
            new AuthoredLevelCommand(entry, 4, [new(2, "fixed", 6), new(3, "fixed", 6), new(4, "fixed", 6)]),
            Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, featSelection, [feat], Next(), provider);
        character = RoundTrip(character);
        var before = rules.View(character.Build!.Composition);
        before.CompletionIssues.Should().Contain(issue => issue.Code == "decision.missing"
            && issue.Subject.Id == feat);
        var available = provider.ReadNumericFeatDecisions(character.Build!.Composition).Single();
        available.State.Should().Be("missing");
        Action forgedId = () => provider.Apply(character.Build!.Composition,
            new NumericFeatDecisionCommand("forged", [new("srd521:ability:strength", 2)]));
        Action invalidOption = () => provider.Apply(character.Build!.Composition,
            new NumericFeatDecisionCommand(available.DecisionId, [new("srd521:ability:strength", 1)]));
        forgedId.Should().Throw<ArgumentException>();
        invalidOption.Should().Throw<ArgumentException>();
        character.ApplyCompositionEdit(rules, provider,
            new NumericFeatDecisionCommand(available.DecisionId, [new("srd521:ability:strength", 2)]), Next(), provider);

        // act - use the real Ruleset composition codec and the authored level reconciler.
        var reopened = policy.DeserializePersistedComposition(JsonSerializer.Serialize((CharacterComposition)character.Build!.Composition));
        provider.ValidatePersistedComposition(reopened);
        var revised = Character.Reconstitute(character.Id, owner, character.Name,
            new CharacterBuild(policy, key.Content, reopened));
        var atFour = rules.View(revised.Build!.Composition);
        revised.ApplyCompositionEdit(rules, provider, new AuthoredLevelCommand(entry, 3, []), Next(), provider);
        var atThree = rules.View(revised.Build!.Composition);
        provider.ReadNumericFeatDecisions(revised.Build!.Composition).Single().State.Should().Be("dormant");
        Action dormantWrite = () => provider.Apply(revised.Build!.Composition,
            new NumericFeatDecisionCommand(available.DecisionId, [new("srd521:ability:constitution", 2)]));
        dormantWrite.Should().Throw<ArgumentException>();
        revised = RoundTrip(revised);
        revised.ApplyCompositionEdit(rules, provider, new AuthoredLevelCommand(entry, 4, []), Next(), provider);
        var restored = rules.View(revised.Build!.Composition);

        // assert
        atFour.Abilities.Single(item => item.Id == "strength").Score.Should().Be(17);
        atFour.FeatAbilityContributions.Should().ContainSingle(item =>
            item.AbilityElementId == "srd521:ability:strength" && item.Applied == 2);
        atThree.Abilities.Single(item => item.Id == "strength").Score.Should().Be(15);
        atThree.FeatAbilityContributions.Should().BeEmpty();
        restored.Abilities.Single(item => item.Id == "strength").Score.Should().Be(17);
        BuildRules.Facts(revised.Build!.Composition).FeatAbilityDecisions!.Decisions.Should().ContainSingle();

        // act - replace the same occurrence's decision and advance to a second opportunity.
        revised = RoundTrip(revised);
        revised.ApplyCompositionEdit(rules, provider, new NumericFeatDecisionCommand(available.DecisionId,
            [new("srd521:ability:strength", 1), new("srd521:ability:constitution", 1)]), Next(), provider);
        revised = RoundTrip(revised);
        var split = rules.View(revised.Build!.Composition);
        revised.ApplyCompositionEdit(rules, provider,
            new AuthoredLevelCommand(entry, 6, [new(5, "fixed", 6), new(6, "fixed", 6)]), Next(), provider);
        revised = RoundTrip(revised);
        revised.RecordChoice(rules, root + "/class/" + fighter + "/feat-6", [feat], Next(), provider);
        revised = RoundTrip(revised);
        var decisions = provider.ReadNumericFeatDecisions(revised.Build!.Composition);
        var second = decisions.Single(item => item.State == "missing");
        revised.ApplyCompositionEdit(rules, provider,
            new NumericFeatDecisionCommand(second.DecisionId, [new("srd521:ability:strength", 2)]), Next(), provider);
        revised = RoundTrip(revised);
        var repeated = rules.View(revised.Build!.Composition);

        // assert
        split.Abilities.Single(item => item.Id == "strength").Score.Should().Be(16);
        split.Abilities.Single(item => item.Id == "constitution").Score.Should().Be(16);
        split.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(40);
        repeated.Abilities.Single(item => item.Id == "strength").Score.Should().Be(18);
        provider.ReadNumericFeatDecisions(revised.Build!.Composition).Should().HaveCount(2)
            .And.OnlyContain(item => item.State == "active");
    }

    [TestMethod]
    public void FighterChampionAndDefenseSurviveCompositionRoundTripAndLevelChanges()
    {
        // arrange - the actual authored pack, aggregate and capability, without a storage provider.
        const string root = "srd521:character:authored-fighter";
        const string classSelection = root + "/class";
        const string fighter = classSelection + "/srd521:class:fighter";
        const string skills = fighter + "/skills";
        const string subclass = fighter + "/subclass";
        const string equipment = fighter + "/equipment";
        const string style = fighter + "/fighting-style";
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var pack = interpreter.Interpret(reader.Read(stream));
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version, root, "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key], [key.Content], [key.Content]));
        var mechanics = DndMechanicRegistry.CreateDefault();
        var rules = new BuildRules(pack, key.Content, policy, mechanics);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy, mechanics);
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Fighter", new CharacterBuild(policy, key.Content, rules.Initialize(key.Content)));
        long revision = 0;
        EditAcceptanceCandidate Next()
        {
            return EditAcceptanceCandidate.Create(Guid.NewGuid(), revision++);
        }
        Character RoundTrip(Character source)
        {
            var json = JsonSerializer.Serialize((CharacterComposition)source.Build!.Composition);
            var composition = policy.DeserializePersistedComposition(json);
            provider.ValidatePersistedComposition(composition);
            return Character.Reconstitute(source.Id, owner, source.Name, new CharacterBuild(policy, key.Content, composition));
        }

        // act - use the real aggregate and reconciler for choices, level and equipment.
        character.ChangeAbilityGeneration(rules, "physical-dice", false, Next(), provider);
        character = RoundTrip(character);
        character.AssignAbilityScores(rules, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 13, ["constitution"] = 14,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        }, Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, classSelection, ["srd521:class:fighter"], Next(), provider);
        character = RoundTrip(character);
        rules.View(character.Build!.Composition).Selections.Should().NotContain(item => item.Id == subclass);
        character.RecordChoice(rules, skills, ["srd521:skill:athletics", "srd521:skill:perception"], Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, equipment, ["srd521:fighter-package:a"], Next(), provider);
        character = RoundTrip(character);
        character.ClaimEquipment(rules, equipment, Next(), provider);
        character = RoundTrip(character);
        var armor = BuildRules.Facts(character.Build!.Composition).Receipts.Single().Items
            .Single(item => item.ElementId == "srd521:item:chain-mail").Id;
        character.Equip(rules, armor, null, Next(), provider);
        character = RoundTrip(character);
        rules.View(character.Build!.Composition).Statistics.Single(item => item.Id == "armor-class").Value.Should().Be(16);
        character.RecordChoice(rules, style, ["srd521:fighting-style:defense"], Next(), provider);
        character = RoundTrip(character);
        rules.View(character.Build!.Composition).Statistics.Single(item => item.Id == "armor-class").Value.Should().Be(17);
        var entry = BuildRules.Facts(character.Build!.Composition).AuthoredAdvancement!.Entries.Single().EntryId;
        character.ApplyCompositionEdit(rules, provider,
            new AuthoredLevelCommand(entry, 3, [new(2, "fixed", 6), new(3, "fixed", 6)]), Next(), provider);
        character = RoundTrip(character);
        rules.View(character.Build!.Composition).Selections.Should().Contain(item => item.Id == subclass);
        character.RecordChoice(rules, subclass, ["srd521:subclass:champion"], Next(), provider);

        // act - serialize the production composition and reconstitute a distinct aggregate.
        var reopened = RoundTrip(character);

        // assert - the round trip is an in-process substitute, not database persistence.
        reopened.Should().NotBeSameAs(character);
        var view = rules.View(reopened.Build!.Composition);
        view.Statistics.Single(item => item.Id == "armor-class").Value.Should().Be(17);
        view.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(28);
        view.Statistics.Single(item => item.Id == "athletics-proficiency-contribution").Value.Should().Be(2);
        view.Statistics.Single(item => item.Id == "perception-proficiency-contribution").Value.Should().Be(2);
        view.Selections.Single(item => item.Id == skills).Answers.Should().Equal("srd521:skill:athletics", "srd521:skill:perception");
        view.Selections.Single(item => item.Id == subclass).Answers.Should().ContainSingle().Which.Should().Be("srd521:subclass:champion");
        view.Entries.Select(item => item.Name).Should().Contain("Improved Critical").And.Contain("Action Surge");
        reopened.ApplyCompositionEdit(rules, provider, new AuthoredLevelCommand(entry, 2, []), Next(), provider);
        reopened = RoundTrip(reopened);
        rules.View(reopened.Build!.Composition).Selections.Should().NotContain(item => item.Id == subclass);
        reopened.ApplyCompositionEdit(rules, provider, new AuthoredLevelCommand(entry, 3, []), Next(), provider);
        reopened = RoundTrip(reopened);
        rules.View(reopened.Build!.Composition).Selections.Single(item => item.Id == subclass).Answers
            .Should().ContainSingle().Which.Should().Be("srd521:subclass:champion");

        // act - retain real unresolved decisions while advancing through representative breakpoints.
        reopened.ApplyCompositionEdit(rules, provider,
            new AuthoredLevelCommand(entry, 5, [new(4, "fixed", 6), new(5, "fixed", 6)]), Next(), provider);
        reopened = RoundTrip(reopened);
        var levelFive = rules.View(reopened.Build!.Composition);
        levelFive.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(44);
        levelFive.Statistics.Single(item => item.Id == "proficiency-bonus").Value.Should().Be(3);
        levelFive.Statistics.Single(item => item.Id == "athletics-proficiency-contribution").Value.Should().Be(3);
        levelFive.Statistics.Single(item => item.Id == "second-wind-maximum-uses").Value.Should().Be(3);
        levelFive.Statistics.Single(item => item.Id == "attack-action-attacks").Value.Should().Be(2);
        var featFour = levelFive.Selections.Single(item => item.Id == fighter + "/feat-4");
        featFour.CandidateResults.Single().Eligibility.State.Should().Be(EligibilityState.Eligible);
        reopened.RecordChoice(rules, featFour.Id, ["srd521:general-feat:ability-score-improvement"], Next(), provider);
        reopened = RoundTrip(reopened);
        var abilityDecision = provider.ReadNumericFeatDecisions(reopened.Build!.Composition).Single();
        abilityDecision.State.Should().Be("missing");
        reopened.ApplyCompositionEdit(rules, provider,
            new NumericFeatDecisionCommand(abilityDecision.DecisionId, [new("srd521:ability:strength", 2)]),
            Next(), provider);
        reopened = RoundTrip(reopened);
        var levelFiveWithIncrease = rules.View(reopened.Build!.Composition);
        levelFiveWithIncrease.Abilities.Single(item => item.Id == "strength").Score.Should().Be(17);
        levelFiveWithIncrease.FeatAbilityContributions.Should().ContainSingle(item =>
            item.AbilityElementId == "srd521:ability:strength" && item.Applied == 2);
        levelFive.Entries.Select(item => item.Name).Should().Contain("Extra Attack").And.Contain("Tactical Shift");
        reopened.ApplyCompositionEdit(rules, provider,
            new AuthoredLevelCommand(entry, 10, [new(6, "fixed", 6), new(7, "fixed", 6), new(8, "fixed", 6), new(9, "fixed", 6), new(10, "fixed", 6)]), Next(), provider);
        reopened = RoundTrip(reopened);
        var levelTen = rules.View(reopened.Build!.Composition);
        levelTen.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(84);
        levelTen.Statistics.Single(item => item.Id == "proficiency-bonus").Value.Should().Be(4);
        levelTen.Statistics.Single(item => item.Id == "second-wind-maximum-uses").Value.Should().Be(4);
        levelTen.Statistics.Single(item => item.Id == "indomitable-maximum-uses").Value.Should().Be(1);
        levelTen.Entries.Select(item => item.Name).Should().Contain("Heroic Warrior").And.Contain("Indomitable");
        levelTen.Selections.Should().Contain(item => item.Id.EndsWith("/additional-style", StringComparison.Ordinal));
        levelTen.Selections.Single(item => item.Id == skills).Answers.Should().Equal("srd521:skill:athletics", "srd521:skill:perception");
        levelTen.Selections.Single(item => item.Id == subclass).Answers.Should().ContainSingle().Which.Should().Be("srd521:subclass:champion");
        reopened.ApplyCompositionEdit(rules, provider,
            new AuthoredLevelCommand(entry, 20, [
                new(11, "fixed", 6), new(12, "fixed", 6), new(13, "fixed", 6), new(14, "fixed", 6), new(15, "fixed", 6),
                new(16, "fixed", 6), new(17, "fixed", 6), new(18, "fixed", 6), new(19, "fixed", 6), new(20, "fixed", 6)
            ]), Next(), provider);
        reopened = RoundTrip(reopened);
        var levelTwenty = rules.View(reopened.Build!.Composition);
        levelTwenty.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(164);
        levelTwenty.Statistics.Single(item => item.Id == "proficiency-bonus").Value.Should().Be(6);
        levelTwenty.Statistics.Single(item => item.Id == "attack-action-attacks").Value.Should().Be(4);
        levelTwenty.Statistics.Single(item => item.Id == "action-surge-maximum-uses").Value.Should().Be(2);
        levelTwenty.Statistics.Single(item => item.Id == "indomitable-maximum-uses").Value.Should().Be(3);
        levelTwenty.Entries.Select(item => item.Name).Should().Contain("Survivor").And.Contain("Superior Critical");
        levelTwenty.Selections.Should().Contain(item => item.Id.EndsWith("/feat-19", StringComparison.Ordinal));
        reopened.Equip(rules, null, null, Next(), provider);
        rules.View(reopened.Build!.Composition).Statistics.Single(item => item.Id == "armor-class").Value.Should().Be(11);
    }
}
