using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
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

        accepted.Version.Should().Be(4);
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
    public void CorrectionReplacesOnlyOneGainAndPreservesChoicesAndOtherCharacterFacts()
    {
        var (character, rules, provider, entryId) = CorrectionFixture(2);
        var before = character.Build!.Composition;
        var beforeFacts = BuildRules.Facts(before);
        var beforeAdvancement = beforeFacts.Advancement!;
        var otherGains = beforeAdvancement.HitPointGains
            .Where(gain => gain.ClassLevel != 3).ToArray();
        var target = beforeAdvancement.HitPointGains.Single(gain => gain.ClassLevel == 3);
        var operationId = Guid.NewGuid();

        character.ApplyCompositionEdit(rules, provider,
            new FighterHitPointGainCorrectionCommand(
                operationId,
                Guid.Parse(target.GainId),
                FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll,
                8),
            provider);

        var afterFacts = BuildRules.Facts(character.Build!.Composition);
        var afterAdvancement = afterFacts.Advancement!;
        var corrected = afterAdvancement.HitPointGains.Single(gain => gain.GainId == target.GainId);
        corrected.GainId.Should().Be(target.GainId);
        corrected.Method.Should().Be(FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll);
        corrected.RawInput.Should().Be(8);
        corrected.ConstitutionModifierAtGain.Should().Be(2);
        corrected.AcceptedBase.Should().Be(10);
        corrected.LastCorrectionOperationId.Should().Be(operationId);
        afterAdvancement.HitPointGains.Where(gain => gain.ClassLevel != 3)
            .Should().BeEquivalentTo(otherGains);
        afterAdvancement.ClassChoices.Should().BeEquivalentTo(beforeAdvancement.ClassChoices);
        afterFacts.Choices.Should().BeEquivalentTo(beforeFacts.Choices);
        afterFacts.Inputs.Should().BeEquivalentTo(beforeFacts.Inputs);
        afterFacts.Receipts.Should().BeEquivalentTo(beforeFacts.Receipts);
        afterFacts.OptionOverrides.Should().BeEquivalentTo(beforeFacts.OptionOverrides);
        afterFacts.SourceIds.Should().BeEquivalentTo(beforeFacts.SourceIds);
        afterFacts.WieldIntents.Should().BeEquivalentTo(beforeFacts.WieldIntents);

        var persisted = JsonSerializer.Serialize((CharacterComposition)character.Build!.Composition);
        var reopened = (CharacterComposition)new Ruleset().DeserializePersistedComposition(persisted);
        var reopenedGain = BuildRules.Facts(reopened).Advancement!.HitPointGains
            .Single(gain => gain.GainId == target.GainId);
        reopenedGain.LastCorrectionOperationId.Should().Be(operationId);
        reopenedGain.AcceptedBase.Should().Be(10);
    }

    [TestMethod]
    public void FixedCorrectionUsesThePinnedFixedFormulaWithoutTheRolledMinimum()
    {
        var (character, rules, provider, _) = CorrectionFixture(-2);
        var target = BuildRules.Facts(character.Build!.Composition).Advancement!.HitPointGains
            .Single(gain => gain.ClassLevel == 3);

        character.ApplyCompositionEdit(rules, provider,
            new FighterHitPointGainCorrectionCommand(
                Guid.NewGuid(),
                Guid.Parse(target.GainId),
                FighterAdvancementFacts.HitPointGainMethod.Fixed,
                null),
            provider);

        var corrected = BuildRules.Facts(character.Build!.Composition).Advancement!.HitPointGains
            .Single(gain => gain.GainId == target.GainId);
        corrected.RawInput.Should().Be(6);
        corrected.ConstitutionModifierAtGain.Should().Be(-2);
        corrected.AcceptedBase.Should().Be(4);
    }

    [TestMethod]
    public void ApplicationCorrectionUsesTheSavedFreshPreviewResult()
    {
        var (character, rules, provider, _) = CorrectionFixture(2);
        var target = BuildRules.Facts(character.Build!.Composition).Advancement!.HitPointGains
            .Single(gain => gain.ClassLevel == 2);
        var preview = new FighterApplicationGainCorrectionPreview(
            Guid.NewGuid(),
            Guid.Parse(target.GainId),
            FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
            RawInput: 9);
        var savedPreview = JsonSerializer.Serialize(preview);
        var reopenedPreview = JsonSerializer.Deserialize<FighterApplicationGainCorrectionPreview>(savedPreview)!;

        character.ApplyCompositionEdit(rules, provider, reopenedPreview.ToConfirmedCommand(), provider);

        var corrected = BuildRules.Facts(character.Build!.Composition).Advancement!.HitPointGains
            .Single(gain => gain.GainId == target.GainId);
        corrected.Method.Should().Be(FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll);
        corrected.RawInput.Should().Be(9);
        corrected.AcceptedBase.Should().Be(11);
        corrected.LastCorrectionOperationId.Should().Be(preview.OperationId);
    }

    [TestMethod]
    public void PendingGainCorrectionClearsOldBaseAndResolvesOnceWhenRealModifierAppears()
    {
        var (character, rules, provider, entryId) = CorrectionFixture(null);
        var target = BuildRules.Facts(character.Build!.Composition).Advancement!.HitPointGains
            .Single(gain => gain.ClassLevel == 3);
        var operationId = Guid.NewGuid();
        character.ApplyCompositionEdit(rules, provider,
            new FighterHitPointGainCorrectionCommand(
                operationId,
                Guid.Parse(target.GainId),
                FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
                1),
            provider);

        var pendingFacts = BuildRules.Facts(character.Build!.Composition).Advancement!;
        var pending = pendingFacts.HitPointGains.Single(gain => gain.GainId == target.GainId);
        pending.Method.Should().Be(FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll);
        pending.RawInput.Should().Be(1);
        pending.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Pending);
        pending.ConstitutionModifierAtGain.Should().BeNull();
        pending.AcceptedBase.Should().BeNull();
        provider.ProjectHitPoints(character.Build!.Composition, null).MaximumHitPoints.Should().BeNull();

        var withConstitution = rules.AssignAbilities(
            character.Build!.Composition,
            new Dictionary<string, int> { ["constitution"] = 14 });
        var resolved = provider.Apply(withConstitution,
            new FighterLevelCommand(entryId, 4, []));
        var resolvedAdvancement = BuildRules.Facts(resolved).Advancement!;
        var onceResolved = resolvedAdvancement.HitPointGains.Single(gain => gain.GainId == target.GainId);
        onceResolved.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        onceResolved.ConstitutionModifierAtGain.Should().Be(2);
        onceResolved.AcceptedBase.Should().Be(3);
        onceResolved.LastCorrectionOperationId.Should().Be(operationId);
        provider.ProjectHitPoints(resolved, 2).MaximumHitPoints.Should().Be(32);

        var resolvedAgain = provider.Apply(resolved, new FighterLevelCommand(entryId, 4, []));
        BuildRules.Facts(resolvedAgain).Advancement!.HitPointGains
            .Single(gain => gain.GainId == target.GainId).Should().BeEquivalentTo(onceResolved);
    }

    [TestMethod]
    public void InvalidCorrectionDoesNotMutateCharacterFactsOrRevisionCandidate()
    {
        var (character, rules, provider, _) = CorrectionFixture(2);
        var originalBuild = character.Build;
        var target = BuildRules.Facts(originalBuild!.Composition).Advancement!.HitPointGains
            .Single(gain => gain.ClassLevel == 3);
        var invalidCommands = new[]
        {
            new FighterHitPointGainCorrectionCommand(
                Guid.NewGuid(), Guid.NewGuid(), FighterAdvancementFacts.HitPointGainMethod.Fixed, null),
            new FighterHitPointGainCorrectionCommand(
                Guid.NewGuid(), Guid.Parse(BuildRules.Facts(originalBuild.Composition).Advancement!
                    .HitPointGains.Single(gain => gain.ClassLevel == 1).GainId),
                FighterAdvancementFacts.HitPointGainMethod.Fixed, null),
            new FighterHitPointGainCorrectionCommand(
                Guid.NewGuid(), Guid.Parse(target.GainId),
                FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 0),
            new FighterHitPointGainCorrectionCommand(
                Guid.NewGuid(), Guid.Parse(target.GainId),
                FighterAdvancementFacts.HitPointGainMethod.Fixed, 4),
            new FighterHitPointGainCorrectionCommand(
                Guid.Empty, Guid.Parse(target.GainId),
                FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 5),
            new FighterHitPointGainCorrectionCommand(
                Guid.NewGuid(), Guid.Parse(target.GainId),
                (FighterAdvancementFacts.HitPointGainMethod)99, 5)
        };

        foreach (var command in invalidCommands)
        {
            Action apply = () => character.ApplyCompositionEdit(rules, provider, command, provider);
            apply.Should().Throw<FighterHitPointGainCorrectionException>();
            character.Build.Should().BeSameAs(originalBuild);
        }

        var repeatedId = Guid.NewGuid();
        var acceptedTarget = BuildRules.Facts(character.Build!.Composition).Advancement!
            .HitPointGains.Single(gain => gain.ClassLevel == 3);
        character.ApplyCompositionEdit(rules, provider,
            new FighterHitPointGainCorrectionCommand(repeatedId, Guid.Parse(acceptedTarget.GainId),
                FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 5), provider);
        var afterFirst = character.Build;
        Action reuse = () => character.ApplyCompositionEdit(rules, provider,
            new FighterHitPointGainCorrectionCommand(repeatedId, Guid.Parse(acceptedTarget.GainId),
                FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 6), provider);
        reuse.Should().Throw<FighterHitPointGainCorrectionException>()
            .Which.Kind.Should().Be(FighterHitPointGainCorrectionException.FailureKind.OperationIdentityConflict);
        character.Build.Should().BeSameAs(afterFirst);
    }

    [TestMethod]
    [DataRow("1.0.0", 1)]
    [DataRow("1.1.0", 2)]
    [DataRow("1.1.0", 3)]
    public void ExactPersistedV1V2AndV3FactsUpcastWithoutLosingPinSpecificIntent(string packVersion, int legacyVersion)
    {
        var (binding, _, lifecycle, buildRules) = Fixture(packVersion);
        var started = lifecycle.StartFighter(BuildRules.Facts(buildRules.Initialize(binding)).Advancement!,
            Guid.Parse(EntryId), $"{CharacterElementId}/class", 2);
        var legacy = lifecycle.SetFighterLevel(started, EntryId, legacyVersion == 1 ? 2 : 4,
            legacyVersion == 1 ? [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]
                : [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                   new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                   new(4, FighterAdvancementFacts.HitPointGainMethod.Fixed)], 2);
        if (legacyVersion == 3)
        {
            var mixed = lifecycle.SetFighterLevelWithGainIntents(started, EntryId, 4,
            [
                new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                new(3, FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll, 4),
                new(4, FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 7)
            ], 2);
            legacy = new FighterAdvancementFacts(3, mixed.Entries, mixed.ClassChoices,
                mixed.HitPointGains, []);
        }

        if (legacyVersion >= 2)
        {
            var path = new[] { FighterElementId, "class-level:4" };
            var choice = new FighterAdvancementFacts.ClassChoice(EntryId, path, "advancement",
                ["srd521:general-feat:ability-score-improvement"]);
            var numeric = new FighterAdvancementFacts.AbilityIncreaseDecision(EntryId, path, "advancement",
                "srd521:general-feat:ability-score-improvement", "ability-increase",
                [new("srd521:ability:strength", 2)]);
            legacy = new FighterAdvancementFacts(legacyVersion, legacy.Entries, [choice], legacy.HitPointGains, [numeric]);
        }

        var sourceComposition = WithAdvancement(buildRules.Initialize(binding), legacy);
        var persistedFixture = JsonSerializer.Serialize(sourceComposition);
        using (var document = JsonDocument.Parse(persistedFixture))
        {
            var advancement = document.RootElement.GetProperty("Facts").GetProperty("Advancement");
            advancement.GetProperty("Version").GetInt32().Should().Be(legacyVersion);
            advancement.TryGetProperty("AbilityIncreases", out _).Should().Be(legacyVersion >= 2);
            advancement.GetProperty("HitPointGains").EnumerateArray()
                .Select(gain => gain.EnumerateObject().Any(property =>
                    property.Name == nameof(FighterAdvancementFacts.HitPointGain.LastCorrectionOperationId)))
                .Should().OnlyContain(hasLink => !hasLink);
        }

        var decoder = new Ruleset();
        var decoded = (CharacterComposition)decoder.DeserializePersistedComposition(persistedFixture);
        var current = BuildRules.Facts(decoded).Advancement!;
        current.Version.Should().Be(4);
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

    private static (Character Character, BuildRules Rules, CharacterAdvancementCapabilityProvider Provider, Guid EntryId)
        CorrectionFixture(int? constitutionModifier)
    {
        var (binding, pack, lifecycle, rules) = Fixture("1.1.0");
        var provider = new CharacterAdvancementCapabilityProvider(
            new("DND5E5", binding.PackId, binding.PackVersion, binding.CharacterElementId,
                "character-advancement", 1),
            pack.RawPackSha256,
            pack.Elements[FighterElementId].Property<FighterAdvancementProperty>()!,
            pack);
        var composition = rules.Initialize(binding);
        composition = rules.ChangeAbilityGeneration(composition, "physical-dice", false);
        composition = rules.RecordChoice(
            composition, $"{CharacterElementId}/class", [FighterElementId]);
        var entryId = Guid.Parse(EntryId);
        var started = lifecycle.StartFighter(
            BuildRules.Facts(composition).Advancement!,
            entryId,
            $"{CharacterElementId}/class",
            constitutionModifier);
        var advanced = lifecycle.SetFighterLevelWithGainIntents(started, EntryId, 4,
        [
            new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
            new(3, FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll, 4),
            new(4, FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 7)
        ], constitutionModifier);
        composition = WithAdvancement(composition, advanced);
        provider.ValidateAdvancementBuild(composition);
        var character = Character.Create(Guid.NewGuid(), "Correction fixture",
            new CharacterBuild(rules, binding, composition));
        return (character, rules, provider, entryId);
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
