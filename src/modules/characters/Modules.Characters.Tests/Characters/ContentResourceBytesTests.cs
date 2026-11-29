using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using Moq;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ContentResourceBytesTests
{
    private const string ResourceName = "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json";
    private const string ReferenceHash = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";
    private const string F05ResourceName = "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json";
    private const string F05Hash = "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D";

    [TestMethod]
    public void EmbeddedCatalog_PreservesTheReferenceResourceByteDigest()
    {
        var (catalog, interpreter) = CreateCatalog();
        catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, ResourceName);

        var document = catalog.GetContentPackDocument(ReferenceBinding());
        document.RawPackSha256.Should().Be(ReferenceHash);
        interpreter.Interpret(document).Elements.Values
            .Should().OnlyContain(element => element.SourceId == "source:srd-5.2.1");
    }

    [TestMethod]
    public void EmbeddedCatalog_LoadsTheF05RawBytesAndAttributesEveryElement()
    {
        var document = LoadF05Document();
        document.Id.Should().Be("srd-5.2.1-f05");
        document.Version.Should().Be("1.0.0");
        document.RawPackSha256.Should().Be(F05Hash);
        document.Sources.Should().ContainSingle(source =>
            source.Id == "source:srd-5.2.1" && source.Name == "SRD 5.2.1");
        document.Elements.Values.Should().OnlyContain(element =>
            element.SourceId == "source:srd-5.2.1");
    }

    [TestMethod]
    public void EmbeddedF05_DeclaresFixedHitPointProgressionAndExplicitFeatureQuantities()
    {
        var document = LoadF05Document();
        var fighter = FighterElement(document);
        var advancement = FighterAdvancement(document);
        var levels = advancement.GetProperty("classLevels").EnumerateArray().ToArray();

        levels.Should().HaveCount(20);
        advancement.GetProperty("hitPointDie").GetInt32().Should().Be(10);
        levels[0].TryGetProperty("fixedHitPointGain", out _).Should().BeFalse();
        fighter.GetProperty("rules").EnumerateArray()
            .Single(rule => rule.GetProperty("id").GetString() == "hit-points")
            .GetProperty("value").GetString().Should().Be("10 + constitution.modifier");

        foreach (var level in levels.Skip(1))
        {
            var gain = level.GetProperty("fixedHitPointGain");
            gain.GetProperty("base").GetInt32().Should().Be(6);
            gain.GetProperty("abilityModifier").GetString().Should().Be("constitution");
            FixedHitPointGain(level, 2).Should().Be(8);
            FixedHitPointGain(level, -1).Should().Be(5);
        }

        var startingHitPointsAtConstitutionModifierTwo = 12;
        (startingHitPointsAtConstitutionModifierTwo
            + levels.Skip(1).Take(4).Sum(level => FixedHitPointGain(level, 2)))
            .Should().Be(44);
        (startingHitPointsAtConstitutionModifierTwo
            + levels.Skip(1).Sum(level => FixedHitPointGain(level, 2)))
            .Should().Be(164);

        Level(advancement, 2).GetProperty("actionSurgeUses").GetInt32().Should().Be(1);
        Level(advancement, 17).GetProperty("actionSurgeUses").GetInt32().Should().Be(2);
        Level(advancement, 5).GetProperty("extraAttackCount").GetInt32().Should().Be(2);
        Level(advancement, 11).GetProperty("extraAttackCount").GetInt32().Should().Be(3);
        Level(advancement, 20).GetProperty("extraAttackCount").GetInt32().Should().Be(4);

        fighter.GetProperty("rules").EnumerateArray().Count(rule =>
            rule.GetProperty("kind").GetString() == "grant"
            && rule.GetProperty("target").GetString() == "srd521:feature:second-wind")
            .Should().Be(1);
        var levelGrants = levels
            .Where(level => level.TryGetProperty("grants", out _))
            .SelectMany(level => level.GetProperty("grants").EnumerateArray())
            .Select(grant => grant.GetString());
        levelGrants.Should().NotContain("srd521:feature:second-wind");
    }

    [TestMethod]
    public void EmbeddedF05_DeclaresAbilityScoreAndAnyFeatChoiceSemanticsAtEachOpportunity()
    {
        var advancement = FighterAdvancement(LoadF05Document());
        var asi = advancement.GetProperty("abilityScoreImprovement");

        asi.GetProperty("category").GetString().Should().Be("general");
        asi.GetProperty("repeatable").GetBoolean().Should().BeTrue();
        asi.GetProperty("maximumAbilityScore").GetInt32().Should().Be(20);
        var increaseChoices = asi.GetProperty("increaseChoices").EnumerateArray().ToArray();
        increaseChoices.Should().HaveCount(2);
        increaseChoices[0].GetProperty("abilityCount").GetInt32().Should().Be(1);
        increaseChoices[0].GetProperty("increaseEachBy").GetInt32().Should().Be(2);
        increaseChoices[0].TryGetProperty("abilitiesMustDiffer", out _).Should().BeFalse();
        increaseChoices[1].GetProperty("abilityCount").GetInt32().Should().Be(2);
        increaseChoices[1].GetProperty("increaseEachBy").GetInt32().Should().Be(1);
        increaseChoices[1].GetProperty("abilitiesMustDiffer").GetBoolean().Should().BeTrue();

        foreach (var levelNumber in new[] { 4, 6, 8, 12, 14, 16 })
        {
            var choice = Level(advancement, levelNumber).GetProperty("advancementChoice");
            choice.GetProperty("kind").GetString().Should().Be("asi-or-feat");
            choice.GetProperty("featCategoryScope").GetString().Should().Be("any");
            choice.GetProperty("featPrerequisitePolicy").GetString()
                .Should().Be("must-be-met-unless-explicitly-waived");
            choice.GetProperty("featRepeatabilityPolicy").GetString()
                .Should().Be("once-unless-feat-declares-repeatable");
            choice.GetProperty("includesAbilityScoreImprovement").GetBoolean().Should().BeTrue();
        }

        var level19Choice = Level(advancement, 19).GetProperty("advancementChoice");
        level19Choice.GetProperty("kind").GetString().Should().Be("feat");
        level19Choice.GetProperty("featCategoryScope").GetString().Should().Be("any");
        level19Choice.GetProperty("featPrerequisitePolicy").GetString()
            .Should().Be("must-be-met-unless-explicitly-waived");
        level19Choice.GetProperty("featRepeatabilityPolicy").GetString()
            .Should().Be("once-unless-feat-declares-repeatable");
        level19Choice.GetProperty("includesAbilityScoreImprovement").GetBoolean().Should().BeTrue();
        level19Choice.GetProperty("includesEpicBoon").GetBoolean().Should().BeTrue();
    }

    [TestMethod]
    public void EmbeddedCatalog_RejectsDifferentBytesEvenWhenDecodingProducesTheSameText()
    {
        using var resource = typeof(Ruleset).Assembly.GetManifestResourceStream(ResourceName)!;
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        var changedBytes = new byte[] { 0xef, 0xbb, 0xbf }.Concat(buffer.ToArray()).ToArray();
        var assembly = new Mock<Assembly>();
        assembly.Setup(value => value.GetManifestResourceStream(ResourceName))
            .Returns(() => new MemoryStream(changedBytes));
        var (catalog, interpreter) = CreateCatalog();

        catalog.AddEmbeddedPack(assembly.Object, ResourceName);

        var document = catalog.GetContentPackDocument(ReferenceBinding());
        document.RawPackSha256.Should().Be(Convert.ToHexString(SHA256.HashData(changedBytes)));
        document.RawPackSha256.Should().NotBe(ReferenceHash);
        var interpret = () => interpreter.Interpret(document);
        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*published reference content identity has conflicting bytes*");
    }

    private static CharacterContentBinding ReferenceBinding() =>
        new("srd-5.2.1", "0.2.0", "srd521:character:default");

    private static CharacterContentBinding F05Binding() =>
        new("srd-5.2.1-f05", "1.0.0", "srd521:character:default");

    private static ContentPackDocument LoadF05Document()
    {
        var (catalog, _) = CreateCatalog();
        catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05ResourceName);
        return catalog.GetContentPackDocument(F05Binding());
    }

    private static JsonElement FighterElement(ContentPackDocument document) =>
        document.Elements.Values
            .Single(element => element.Id == "srd521:class:fighter")
            .RawElement;

    private static JsonElement FighterAdvancement(ContentPackDocument document) =>
        FighterElement(document).GetProperty("properties").EnumerateArray()
            .Single(property => property.GetProperty("kind").GetString() == "fighter-advancement");

    private static JsonElement Level(JsonElement advancement, int levelNumber) =>
        advancement.GetProperty("classLevels").EnumerateArray()
            .Single(level => level.GetProperty("level").GetInt32() == levelNumber);

    private static int FixedHitPointGain(JsonElement level, int constitutionModifier)
    {
        var gain = level.GetProperty("fixedHitPointGain");
        gain.GetProperty("abilityModifier").GetString().Should().Be("constitution");
        return gain.GetProperty("base").GetInt32() + constitutionModifier;
    }

    private static (CharacterContentCatalog Catalog, ContentPackInterpreter Interpreter) CreateCatalog()
    {
        var interpreter = new ContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new Ruleset()]);
        var registration = new CharacterContentRegistration<ContentPack>(
            [interpreter], contentRulesets, characterRulesets);
        var catalog = new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));
        return (catalog, interpreter);
    }
}
