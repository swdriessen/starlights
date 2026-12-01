using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class DndHitPointGainLedgerTests
{
    private const string F05PackId = "srd-5.2.1-f05";
    private const string CharacterElementId = "srd521:character:default";
    private const string FighterElementId = "srd521:class:fighter";
    private const string EntryId = "11111111-1111-4111-8111-111111111111";

    [TestMethod]
    public void MixedGainMethodsRetainAcceptedFactsAcrossReopenAndLevelRestoration()
    {
        var (binding, pack, lifecycle, buildRules) = Fixture("1.1.0");
        var initial = BuildRules.Facts(buildRules.Initialize(binding)).Advancement!;
        var started = lifecycle.StartFighter(initial, Guid.Parse(EntryId),
            $"{CharacterElementId}/class", 2);
        var accepted = lifecycle.SetFighterLevelWithGainIntents(started, EntryId, 4,
        [
            new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
            new(3, FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll, 4),
            new(4, FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 7)
        ], 2);

        accepted.Version.Should().Be(3);
        var gains = accepted.HitPointGains.OrderBy(gain => gain.ClassLevel).ToArray();
        gains.Select(gain => gain.Method).Should().Equal(
            FighterAdvancementFacts.HitPointGainMethod.Starting,
            FighterAdvancementFacts.HitPointGainMethod.Fixed,
            FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
            FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll);
        gains.Select(gain => gain.RawInput).Should().Equal(10, 6, 4, 7);
        gains.Select(gain => gain.AcceptedBase).Should().Equal(12, 8, 6, 9);
        gains.Select(gain => gain.ConstitutionModifierAtGain).Should().Equal(2, 2, 2, 2);
        var gainIds = gains.Select(gain => gain.GainId).ToArray();

        var lifecycleProjection = lifecycle.ProjectHitPoints(accepted, 2);
        lifecycleProjection.MaximumHitPoints.Should().Be(35);
        lifecycleProjection.Gains.Select(gain => gain.CurrentConstitutionAdjustment)
            .Should().Equal(0, 0, 0, 0);
        lifecycleProjection.Gains.Select(gain => gain.CurrentContribution)
            .Should().Equal(12, 8, 6, 9);

        var composition = WithAdvancement(buildRules.Initialize(binding), accepted);
        var persisted = JsonSerializer.Serialize(composition);
        var reopened = (CharacterComposition)new Ruleset().DeserializePersistedComposition(persisted);
        new Ruleset().Validate(binding, reopened);
        var restoredFacts = BuildRules.Facts(reopened).Advancement!;
        restoredFacts.HitPointGains.Should().BeEquivalentTo(accepted.HitPointGains);
        restoredFacts.ClassChoices.Should().BeEquivalentTo(accepted.ClassChoices);
        restoredFacts.HitPointGains.Select(gain => gain.GainId).Should().Equal(gainIds);
        lifecycle.ProjectHitPoints(restoredFacts, 2).MaximumHitPoints.Should().Be(35);

        var lowered = lifecycle.SetFighterLevel(restoredFacts, EntryId, 2, [], 2);
        lowered.HitPointGains.Select(gain => gain.GainId).Should().Equal(gainIds);
        lifecycle.ProjectHitPoints(lowered, 2).MaximumHitPoints.Should().Be(20);
        var restored = lifecycle.SetFighterLevel(lowered, EntryId, 4, [], 2);
        restored.HitPointGains.Select(gain => gain.GainId).Should().Equal(gainIds);
        restored.HitPointGains.Select(gain => gain.AcceptedBase).Should().Equal(12, 8, 6, 9);
        lifecycle.ProjectHitPoints(restored, 2).MaximumHitPoints.Should().Be(35);

        var constitutionChanged = lifecycle.ProjectHitPoints(restored, 3);
        constitutionChanged.MaximumHitPoints.Should().Be(39);
        constitutionChanged.Gains.Select(gain => gain.Gain.AcceptedBase).Should().Equal(12, 8, 6, 9);
        constitutionChanged.Gains.Select(gain => gain.CurrentConstitutionAdjustment)
            .Should().Equal(1, 1, 1, 1);
    }

    [TestMethod]
    public void RolledMinimumIsNotAppliedToFixedGainAndHistoricalBaseIsNotReclamped()
    {
        var (binding, _, lifecycle, buildRules) = Fixture("1.0.0");
        var started = lifecycle.StartFighter(BuildRules.Facts(buildRules.Initialize(binding)).Advancement!,
            Guid.Parse(EntryId), $"{CharacterElementId}/class", -2);
        var accepted = lifecycle.SetFighterLevelWithGainIntents(started, EntryId, 3,
        [
            new(2, FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll, 1),
            new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)
        ], -2);

        var rolled = accepted.HitPointGains.Single(gain => gain.ClassLevel == 2);
        rolled.RawInput.Should().Be(1);
        rolled.AcceptedBase.Should().Be(1);
        var fixedGain = accepted.HitPointGains.Single(gain => gain.ClassLevel == 3);
        fixedGain.RawInput.Should().Be(6);
        fixedGain.AcceptedBase.Should().Be(4);
        lifecycle.ProjectHitPoints(accepted, -2).MaximumHitPoints.Should().Be(13);

        var changed = lifecycle.ProjectHitPoints(accepted, -1);
        changed.MaximumHitPoints.Should().Be(16);
        changed.Gains.Select(gain => gain.Gain.AcceptedBase).Should().Equal(8, 1, 4);
        changed.Gains.Select(gain => gain.CurrentContribution).Should().Equal(9, 2, 5);
        changed.Gains.Select(gain => gain.CurrentConstitutionAdjustment).Should().Equal(1, 1, 1);
    }

    [TestMethod]
    public void PendingConstitutionPreservesEveryNewMethodAndResolvesOnce()
    {
        var (binding, _, lifecycle, buildRules) = Fixture("1.1.0");
        var started = lifecycle.StartFighter(BuildRules.Facts(buildRules.Initialize(binding)).Advancement!,
            Guid.Parse(EntryId), $"{CharacterElementId}/class", null);
        var pending = lifecycle.SetFighterLevelWithGainIntents(started, EntryId, 4,
        [
            new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
            new(3, FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll, 4),
            new(4, FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 7)
        ], null);

        pending.HitPointGains.Select(gain => gain.State)
            .Should().OnlyContain(state => state == FighterAdvancementFacts.HitPointGainState.Pending);
        pending.HitPointGains.Select(gain => gain.ConstitutionModifierAtGain).Should().OnlyContain(value => value == null);
        pending.HitPointGains.Select(gain => gain.AcceptedBase).Should().OnlyContain(value => value == null);
        pending.HitPointGains.Select(gain => gain.RawInput).Should().Equal(10, 6, 4, 7);
        lifecycle.ProjectHitPoints(pending, null).MaximumHitPoints.Should().BeNull();
        lifecycle.ProjectHitPoints(pending, null).Gains
            .Should().OnlyContain(gain => gain.CurrentContribution == null
                && gain.CurrentConstitutionAdjustment == null);

        var resolved = lifecycle.SetFighterLevelWithGainIntents(pending, EntryId, 4, [], 2);
        resolved.HitPointGains.Select(gain => gain.State)
            .Should().OnlyContain(state => state == FighterAdvancementFacts.HitPointGainState.Accepted);
        resolved.HitPointGains.Select(gain => gain.AcceptedBase).Should().Equal(12, 8, 6, 9);
        lifecycle.ProjectHitPoints(resolved, 2).MaximumHitPoints.Should().Be(35);
    }

    [TestMethod]
    [DataRow("1.0.0", 1)]
    [DataRow("1.1.0", 2)]
    public void ExactPersistedV1AndV2FactsUpcastWithoutLosingPinSpecificIntent(string packVersion, int legacyVersion)
    {
        var (binding, _, lifecycle, buildRules) = Fixture(packVersion);
        var started = lifecycle.StartFighter(BuildRules.Facts(buildRules.Initialize(binding)).Advancement!,
            Guid.Parse(EntryId), $"{CharacterElementId}/class", 2);
        var legacy = lifecycle.SetFighterLevel(started, EntryId, legacyVersion == 1 ? 2 : 4,
            legacyVersion == 1 ? [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]
                : [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                   new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                   new(4, FighterAdvancementFacts.HitPointGainMethod.Fixed)], 2);
        if (legacyVersion == 2)
        {
            var path = new[] { FighterElementId, "class-level:4" };
            var choice = new FighterAdvancementFacts.ClassChoice(EntryId, path, "advancement",
                ["srd521:general-feat:ability-score-improvement"]);
            var numeric = new FighterAdvancementFacts.AbilityIncreaseDecision(EntryId, path, "advancement",
                "srd521:general-feat:ability-score-improvement", "ability-increase",
                [new("srd521:ability:strength", 2)]);
            legacy = new FighterAdvancementFacts(2, legacy.Entries, [choice], legacy.HitPointGains, [numeric]);
        }

        var sourceComposition = WithAdvancement(buildRules.Initialize(binding), legacy);
        var persistedFixture = JsonSerializer.Serialize(sourceComposition);
        using (var document = JsonDocument.Parse(persistedFixture))
        {
            var advancement = document.RootElement.GetProperty("Facts").GetProperty("Advancement");
            advancement.GetProperty("Version").GetInt32().Should().Be(legacyVersion);
            advancement.TryGetProperty("AbilityIncreases", out _).Should().Be(legacyVersion == 2);
        }

        var decoder = new Ruleset();
        var decoded = (CharacterComposition)decoder.DeserializePersistedComposition(persistedFixture);
        var current = BuildRules.Facts(decoded).Advancement!;
        current.Version.Should().Be(3);
        current.Entries.Should().BeEquivalentTo(legacy.Entries);
        current.ClassChoices.Should().BeEquivalentTo(legacy.ClassChoices);
        current.HitPointGains.Should().BeEquivalentTo(legacy.HitPointGains);
        current.HitPointGains.Select(gain => gain.GainId)
            .Should().Equal(legacy.HitPointGains.Select(gain => gain.GainId));
        current.AbilityIncreases.Should().BeEquivalentTo(legacy.AbilityIncreases ?? []);
        decoder.Validate(binding, decoded);

        var wrongBinding = new CharacterContentBinding(F05PackId,
            packVersion == "1.0.0" ? "1.1.0" : "1.0.0", CharacterElementId);
        Action wrongPin = () => decoder.Validate(wrongBinding, decoded);
        wrongPin.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void UnknownMalformedAndNonDndFactsDoNotReceiveGuessedUpcasts()
    {
        var (binding, _, lifecycle, buildRules) = Fixture("1.1.0");
        var started = lifecycle.StartFighter(BuildRules.Facts(buildRules.Initialize(binding)).Advancement!,
            Guid.Parse(EntryId), $"{CharacterElementId}/class", 2);
        var legacy = lifecycle.SetFighterLevel(started, EntryId, 2,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)], 2);
        var source = JsonSerializer.Serialize(WithAdvancement(buildRules.Initialize(binding), legacy));
        var unknown = JsonNode.Parse(source)!;
        unknown["Facts"]!["Advancement"]!["Version"] = 99;
        Action unknownVersion = () => new Ruleset().DeserializePersistedComposition(unknown.ToJsonString());
        unknownVersion.Should().Throw<InvalidSavedBuildCompositionException>();

        var malformedV2 = JsonNode.Parse(source)!;
        malformedV2["Facts"]!["Advancement"]!["AbilityIncreases"] = null;
        Action missingV2Field = () => new Ruleset().DeserializePersistedComposition(malformedV2.ToJsonString());
        missingV2Field.Should().Throw<InvalidSavedBuildCompositionException>();

        var malformedGain = JsonNode.Parse(source)!;
        malformedGain["Facts"]!["Advancement"]!["HitPointGains"]![1]!["AcceptedBase"] = 3;
        Action inconsistentBase = () => new Ruleset().DeserializePersistedComposition(malformedGain.ToJsonString());
        inconsistentBase.Should().Throw<InvalidSavedBuildCompositionException>();

        var legacyBinding = new CharacterContentBinding(
            "srd-5.2.1", "0.2.0", CharacterElementId);
        var legacyComposition = new Ruleset().Initialize(legacyBinding)
            .Should().BeOfType<CharacterComposition>().Subject;
        var legacyJson = JsonSerializer.Serialize(legacyComposition);
        var reopenedLegacy = (CharacterComposition)new Ruleset().DeserializePersistedComposition(legacyJson);
        reopenedLegacy.Facts!.Advancement.Should().BeNull();
        legacyJson.Should().NotContain("\"Advancement\"");

        var testRuleset = new TestRuleset();
        var testComposition = testRuleset.Initialize(
                new CharacterContentBinding("test-content", "1.0.0", "test:character:default"))
            .Should().BeOfType<TestCharacterComposition>().Subject;
        var testJson = JsonSerializer.Serialize(testComposition);
        testRuleset.DeserializePersistedComposition(testJson).Should()
            .BeOfType<TestCharacterComposition>().Which.Marker.Should().Be("initialized-by-test");
    }

    private static (CharacterContentBinding Binding, ContentPack Pack,
        FighterAdvancementLifecycle Lifecycle, BuildRules BuildRules) Fixture(string version)
    {
        var resource = version == "1.0.0" ? "srd-5.2.1-f05.json" : $"srd-5.2.1-f05-{version}.json";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            $"Starlights.RuleSets.DND5E5.Content.{resource}")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(
            new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding(F05PackId, version, CharacterElementId);
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements[FighterElementId].Property<FighterAdvancementProperty>()!);
        return (binding, pack, lifecycle, new BuildRules(pack, binding));
    }

    private static CharacterComposition WithAdvancement(
        ICharacterComposition composition,
        FighterAdvancementFacts advancement)
    {
        var character = composition.Should().BeOfType<CharacterComposition>().Subject;
        var facts = BuildRules.Facts(character);
        return new CharacterComposition(character.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement, facts.WieldIntents));
    }
}
