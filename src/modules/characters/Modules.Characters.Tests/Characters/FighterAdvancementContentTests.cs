using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterAdvancementContentTests
{
    [TestMethod]
    public void DndInterpreter_ParsesTheCompleteApprovedFighterAndChampionDeclarations()
    {
        var content = Interpret(ReadF05Pack());
        var fighter = content.Elements["srd521:class:fighter"];
        var advancement = fighter.Property<FighterAdvancementProperty>();

        advancement.Should().NotBeNull();
        advancement!.HitPointDie.Should().Be(10);
        advancement.ClassLevels.Should().HaveCount(20);
        advancement.ClassLevels.Select(level => level.Level).Should().Equal(Enumerable.Range(1, 20));
        advancement.ClassLevels[0].FixedHitPointGain.Should().BeNull();
        advancement.ClassLevels[1].FixedHitPointGain.Should()
            .Be(new FighterAdvancementProperty.FixedHitPointGainDeclaration(6, "constitution"));
        foreach (var level in new[] { 4, 6, 8, 12, 14, 16 })
        {
            var opportunity = advancement.ClassLevels[level - 1].AdvancementChoice;
            opportunity.Should().NotBeNull();
            opportunity!.FeatCategoryScope.Should().Be("any");
            opportunity.IncludesAbilityScoreImprovement.Should().BeTrue();
            opportunity.IncludesEpicBoon.Should().BeNull();
        }

        advancement.ClassLevels[18].AdvancementChoice.Should().Be(
            new FighterAdvancementProperty.AdvancementChoiceDeclaration(
                "feat", "any", "must-be-met-unless-explicitly-waived",
                "once-unless-feat-declares-repeatable", true, true,
                FighterAdvancementProperty.FeatLevelPrerequisiteContext
                    .CharacterLevelUnlessFeatSpecifiesClassLevel));
        advancement.ClassLevels[18].AdvancementChoice!.FeatCategoryScope.Should().Be("any");
        advancement.ClassLevels[19].ExtraAttackCount.Should().Be(4);
        advancement.Subclasses.Should().ContainSingle();
        advancement.Subclasses[0].Levels.Select(level => level.Level).Should().Equal(3, 7, 10, 15, 18);
        advancement.Subclasses[0].Levels[1].Choice.Should()
            .Be(new FighterAdvancementProperty.SubclassChoiceDeclaration("fighting-style", 1));
    }

    [TestMethod]
    public void DndInterpreter_PreservesOmittedEpicBoonDeclarationAndRejectsExplicitContradiction()
    {
        var original = JsonNode.Parse(ReadF05Pack())!.AsObject();
        foreach (var level in new[] { 4, 6, 8, 12, 14, 16 })
        {
            var choice = original["elements"]!.AsArray()
                .Single(element => element!["id"]!.GetValue<string>() == "srd521:class:fighter")!
                ["properties"]![0]!["classLevels"]![level - 1]!["advancementChoice"]!.AsObject();
            choice.ContainsKey("includesEpicBoon").Should().BeFalse();
        }

        foreach (var level in new[] { 4, 6, 8, 12, 14, 16, 19 })
        {
            var contradictory = Clone(original);
            contradictory["elements"]!.AsArray()
                .Single(element => element!["id"]!.GetValue<string>() == "srd521:class:fighter")!
                ["properties"]![0]!["classLevels"]![level - 1]!["advancementChoice"]!
                ["includesEpicBoon"] = false;

            var parse = () => Interpret(contradictory.ToJsonString());
            parse.Should().Throw<InvalidOperationException>()
                .WithMessage("*unsupported or invalid declaration*");
        }
    }

    [TestMethod]
    public void DndInterpreter_SeparatesFeatCharacterLevelPrerequisiteFromFighterOpportunityLevel()
    {
        var advancement = Interpret(ReadF05Pack())
            .Elements["srd521:class:fighter"]
            .Property<FighterAdvancementProperty>()!;
        var levelFourOpportunity = advancement.ClassLevels.Single(level => level.Level == 4);
        const int currentFighterClassLevel = 4;
        const int otherClassLevel = 15;
        const int currentCharacterLevel = currentFighterClassLevel + otherClassLevel;
        const int epicBoonMinimumCharacterLevel = 19;

        currentCharacterLevel.Should().BeGreaterThan(currentFighterClassLevel);
        currentCharacterLevel.Should().BeGreaterThanOrEqualTo(epicBoonMinimumCharacterLevel);
        currentFighterClassLevel.Should().Be(levelFourOpportunity.Level);
        currentFighterClassLevel.Should().BeLessThan(epicBoonMinimumCharacterLevel);
        levelFourOpportunity.AdvancementChoice!.FeatCategoryScope.Should().Be("any");
        levelFourOpportunity.AdvancementChoice.IncludesEpicBoon.Should().BeNull();
        levelFourOpportunity.AdvancementChoice!.LevelPrerequisiteContext.Should().Be(
            FighterAdvancementProperty.FeatLevelPrerequisiteContext
                .CharacterLevelUnlessFeatSpecifiesClassLevel);
    }

    [TestMethod]
    public void FighterAdvancementProperty_DeepSnapshotsAllNestedDeclarationCollections()
    {
        var parsed = Interpret(ReadF05Pack())
            .Elements["srd521:class:fighter"]
            .Property<FighterAdvancementProperty>()!;
        var mutableIncreaseChoices = parsed.AbilityScoreImprovement.IncreaseChoices.ToList();
        var mutableClassLevels = parsed.ClassLevels.ToList();
        var mutableClassGrants = parsed.ClassLevels[1].Grants.ToList();
        mutableClassLevels[1] = parsed.ClassLevels[1] with { Grants = mutableClassGrants };
        var mutableSubclassLevels = parsed.Subclasses[0].Levels.ToList();
        var mutableSubclassGrants = parsed.Subclasses[0].Levels[0].Grants.ToList();
        mutableSubclassLevels[0] = parsed.Subclasses[0].Levels[0] with { Grants = mutableSubclassGrants };
        var mutableSubclasses = new List<FighterAdvancementProperty.SubclassAdvancementDeclaration>
        {
            parsed.Subclasses[0] with { Levels = mutableSubclassLevels }
        };
        var snapshotted = new FighterAdvancementProperty(
            parsed.HitPointDie,
            parsed.AbilityScoreImprovement with { IncreaseChoices = mutableIncreaseChoices },
            mutableClassLevels,
            mutableSubclasses);

        mutableIncreaseChoices.Clear();
        mutableClassGrants.Add("forged:grant");
        mutableClassLevels[1] = mutableClassLevels[1] with { SecondWindUses = 99 };
        mutableSubclassGrants.Add("forged:grant");
        mutableSubclassLevels.Clear();
        mutableSubclasses.Clear();

        snapshotted.HasSameDeclarationAs(parsed).Should().BeTrue();
        snapshotted.ClassLevels[1].Grants.Should().NotContain("forged:grant");
        snapshotted.Subclasses.Single().Levels.Should().HaveCount(5);
        snapshotted.Subclasses[0].Levels[0].Grants.Should().NotContain("forged:grant");
    }

    [TestMethod]
    public void DndInterpreter_RejectsMalformedContradictoryOrUnknownAdvancementDeclarations()
    {
        var original = JsonNode.Parse(ReadF05Pack())!.AsObject();
        var invalidPacks = new List<string>();
        var unknownProperty = Clone(original);
        unknownProperty["elements"]!.AsArray()
            .Single(element => element!["id"]!.GetValue<string>() == "srd521:class:fighter")!
            ["properties"]![0]!["unsupported"] = true;
        invalidPacks.Add(unknownProperty.ToJsonString());

        var missingLevel = Clone(original);
        missingLevel["elements"]!.AsArray()
            .Single(element => element!["id"]!.GetValue<string>() == "srd521:class:fighter")!
            ["properties"]![0]!["classLevels"]!.AsArray().RemoveAt(19);
        invalidPacks.Add(missingLevel.ToJsonString());

        var duplicateLevel = Clone(original);
        var duplicateLevels = duplicateLevel["elements"]!.AsArray()
            .Single(element => element!["id"]!.GetValue<string>() == "srd521:class:fighter")!
            ["properties"]![0]!["classLevels"]!.AsArray();
        duplicateLevels[19]!["level"] = 19;
        invalidPacks.Add(duplicateLevel.ToJsonString());

        var contradictoryGain = Clone(original);
        contradictoryGain["elements"]!.AsArray()
            .Single(element => element!["id"]!.GetValue<string>() == "srd521:class:fighter")!
            ["properties"]![0]!["classLevels"]![1]!["fixedHitPointGain"]!["base"] = 5;
        invalidPacks.Add(contradictoryGain.ToJsonString());

        var malformedChampionThreshold = Clone(original);
        malformedChampionThreshold["elements"]!.AsArray()
            .Single(element => element!["id"]!.GetValue<string>() == "srd521:class:fighter")!
            ["properties"]![0]!["subclasses"]![0]!["levels"]![1]!["level"] = 8;
        invalidPacks.Add(malformedChampionThreshold.ToJsonString());

        foreach (var json in invalidPacks)
        {
            var parse = () => Interpret(json);
            parse.Should().Throw<InvalidOperationException>()
                .WithMessage("*unsupported or invalid declaration*");
        }

    }

    [TestMethod]
    public void DndInterpreter_RejectsUnknownPropertyKindsAndFighterDeclarationOnAnotherPin()
    {
        var unknownKind = ReadF05Pack().Replace(
            "\"kind\": \"fighter-advancement\"",
            "\"kind\": \"future-fighter-advancement\"",
            StringComparison.Ordinal);
        var unknown = () => Interpret(unknownKind);
        unknown.Should().Throw<InvalidOperationException>()
            .WithMessage("*unsupported or invalid declaration*");

        var wrongPin = ReadF05Pack().Replace(
            "\"version\": \"1.0.0\"",
            "\"version\": \"1.0.1\"",
            StringComparison.Ordinal);
        var wrongBinding = () => Interpret(wrongPin);
        wrongBinding.Should().Throw<InvalidOperationException>()
            .WithMessage("*unsupported or invalid declaration*");
    }

    private static ContentPack Interpret(string json)
    {
        var registry = new RulesetContentRegistry([new ContentPackInterpreter()]);
        var document = new ContentPackReader(registry).Read(json);
        return new ContentPackInterpreter().Interpret(document);
    }

    private static string ReadF05Pack()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static JsonObject Clone(JsonObject value) => (JsonObject)value.DeepClone();
}
