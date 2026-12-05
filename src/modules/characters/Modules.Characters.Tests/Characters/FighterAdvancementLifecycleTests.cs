using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterAdvancementLifecycleTests
{
    private static readonly CharacterContentBinding _f05Binding = new(
        "srd-5.2.1-f05", "1.0.0", "srd521:character:default");

    [TestMethod]
    public void F05InitializationAddsV1Facts_WhileOldPinsRemainUnchanged()
    {
        var ruleset = new Ruleset();
        var f05 = ruleset.Initialize(_f05Binding).Should().BeOfType<CharacterComposition>().Subject;
        f05.Facts.Should().NotBeNull();
        var f05Facts = f05.Facts!;
        f05Facts.Advancement.Should().NotBeNull();
        f05Facts.Advancement!.Version.Should().Be(1);
        f05Facts.Advancement.Entries.Should().BeEmpty();

        var original = ruleset.Initialize(new("srd-5.2.1", "0.1.0", "srd521:character:default"))
            .Should().BeOfType<CharacterComposition>().Subject;
        original.Facts.Should().BeNull();

        var reference = ruleset.Initialize(new("srd-5.2.1", "0.2.0", "srd521:character:default"))
            .Should().BeOfType<CharacterComposition>().Subject;
        reference.Facts!.Advancement.Should().BeNull();
        JsonSerializer.Serialize(reference).Should().NotContain("\"Advancement\"");
    }

    [TestMethod]
    public void VersionOneLifecycleRejectsSuccessorFactsInsteadOfDiscardingNumericIntent()
    {
        var lifecycle = CreateLifecycle();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.Empty,
            Guid.Parse("11111111-1111-4111-8111-111111111111"), "srd521:character:default/class", null);
        var successor = new FighterAdvancementFacts(2, started.Entries, started.ClassChoices,
            started.HitPointGains,
            [new(started.Entries[0].EntryId, ["srd521:class:fighter", "class-level:4"],
                "advancement", "new:asi", "ability-increase", [new("srd521:ability:strength", 2)])]);
        successor.ValidateStructure();

        Action level = () => lifecycle.SetFighterLevel(successor, started.Entries[0].EntryId, 1, [], null);
        Action choices = () => lifecycle.RevalidateClassChoices(successor);
        Action hitPoints = () => lifecycle.ProjectHitPoints(successor, null);
        Action start = () => lifecycle.StartFighter(
            new FighterAdvancementFacts(2, [], [], [], []), Guid.NewGuid(), "occurrence", null);
        level.Should().Throw<InvalidSavedBuildCompositionException>();
        choices.Should().Throw<InvalidSavedBuildCompositionException>();
        hitPoints.Should().Throw<InvalidSavedBuildCompositionException>();
        start.Should().Throw<InvalidSavedBuildCompositionException>();
        successor.AbilityIncreases.Should().ContainSingle();

        var pack = ReadF05Pack();
        var rules = new BuildRules(pack, _f05Binding);
        var composition = WithAdvancement(rules.Initialize(_f05Binding), successor);
        var provider = new CharacterAdvancementCapabilityProvider(
            new("DND5E5", "srd-5.2.1-f05", "1.0.0", "srd521:character:default", "character-advancement", 1),
            "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D",
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        Action rulesValidation = () => rules.Validate(composition);
        Action providerValidation = () => provider.ValidatePersistedComposition(composition);
        rulesValidation.Should().Throw<InvalidSavedBuildCompositionException>();
        providerValidation.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void SyntheticSuccessorRetainsUnverifiedNumericIntentAcrossLevelReductionAndRestore()
    {
        var pack = ReadSyntheticSuccessorPack();
        var lifecycle = CreateLifecycle(pack);
        var empty = new FighterAdvancementFacts(2, [], [], [], []);
        var started = lifecycle.StartFighter(empty, Guid.Parse("11111111-1111-4111-8111-111111111111"),
            "srd521:character:default/class", null);
        var levelFour = lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 4,
            [Fixed(2), Fixed(3), Fixed(4)], null);
        var path = new[] { "srd521:class:fighter", "class-level:4" };
        var choice = new FighterAdvancementFacts.ClassChoice(
            started.Entries[0].EntryId, path, "advancement", ["synthetic:general-feat:asi"]);
        var numeric = new FighterAdvancementFacts.AbilityIncreaseDecision(
            started.Entries[0].EntryId, path, "advancement", "synthetic:general-feat:asi",
            "ability-increase", [new("srd521:ability:constitution", 2)]);
        var facts = new FighterAdvancementFacts(2, levelFour.Entries, [choice], levelFour.HitPointGains, [numeric]);
        var gainId = facts.HitPointGains.Single(gain => gain.ClassLevel == 4).GainId;

        lifecycle.RevalidateClassChoices(facts).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Unverified);
        var reduced = lifecycle.SetFighterLevel(facts, started.Entries[0].EntryId, 3, [], null);
        reduced.AbilityIncreases.Should().BeEquivalentTo(facts.AbilityIncreases);
        lifecycle.RevalidateClassChoices(reduced).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);
        var restored = lifecycle.SetFighterLevel(reduced, started.Entries[0].EntryId, 4, [], 2);
        restored.AbilityIncreases.Should().BeEquivalentTo(facts.AbilityIncreases);
        restored.HitPointGains.Single(gain => gain.ClassLevel == 4).GainId.Should().Be(gainId);
        restored.HitPointGains.Select(gain => gain.AcceptedBase).Should().Equal(12, 8, 8, 8);
        lifecycle.RevalidateClassChoices(restored).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Unverified);
        Action wrongVersion = () => lifecycle.SetFighterLevel(
            new FighterAdvancementFacts(1, started.Entries, [], started.HitPointGains),
            started.Entries[0].EntryId, 1, [], null);
        wrongVersion.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void SyntheticSuccessorValidatesPinnedNumericReferencesWithoutRequiringCurrentParentAnswer()
    {
        var lifecycle = CreateLifecycle(ReadSyntheticSuccessorPack());
        var started = lifecycle.StartFighter(new FighterAdvancementFacts(2, [], [], [], []),
            Guid.Parse("11111111-1111-4111-8111-111111111111"), "srd521:character:default/class", null);
        var entryId = started.Entries[0].EntryId;
        var path = new[] { "srd521:class:fighter", "class-level:4" };
        var numeric = new FighterAdvancementFacts.AbilityIncreaseDecision(entryId, path, "advancement",
            "synthetic:general-feat:asi", "ability-increase", [new("srd521:ability:constitution", 2)]);
        FighterAdvancementFacts With(FighterAdvancementFacts.AbilityIncreaseDecision decision,
            IReadOnlyList<FighterAdvancementFacts.ClassChoice>? choices = null)
            => new(2, started.Entries, choices ?? [], started.HitPointGains, [decision]);

        // Level 4 is dormant, and the original parent may be absent or replaced.
        lifecycle.ProjectHitPoints(With(numeric), null).MaximumHitPoints.Should().BeNull();
        var replacement = new FighterAdvancementFacts.ClassChoice(entryId, path, "advancement",
            ["srd521:origin-feat:alert"]);
        lifecycle.ProjectHitPoints(With(numeric, [replacement]), null).MaximumHitPoints.Should().BeNull();
        var split = numeric with { Increases = [new("srd521:ability:strength", 1), new("srd521:ability:constitution", 1)] };
        lifecycle.ProjectHitPoints(With(split), null).MaximumHitPoints.Should().BeNull();

        FighterAdvancementFacts.AbilityIncreaseDecision[] invalid =
        [
            numeric with { GrantPath = ["srd521:class:fighter", "class-level:5"] },
            numeric with { DecisionId = "subclass" },
            numeric with { FeatElementId = "synthetic:missing:feat" },
            numeric with { FeatElementId = "srd521:origin-feat:alert" },
            numeric with { ChildDecisionId = "forged-child" },
            numeric with { Increases = [new("srd521:ability:dexterity", 2)] },
            numeric with { Increases = [new("srd521:ability:constitution", 1)] }
        ];
        foreach (var decision in invalid)
        {
            Action project = () => lifecycle.ProjectHitPoints(With(decision), null);
            project.Should().Throw<InvalidSavedBuildCompositionException>();
        }
    }

    [TestMethod]
    public void SyntheticSuccessorProviderStartsAndEditsV2WithoutRegisteringItsBinding()
    {
        var pack = ReadSyntheticSuccessorPack();
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var declaration = pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!;
        // The digest belongs only to these synthetic bytes; no host registration is made.
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256, declaration, pack);
        var rules = new BuildRules(pack, binding);
        var initial = rules.Initialize(binding);
        rules.Validate(initial);
        provider.ValidatePersistedComposition(initial);
        BuildRules.Facts(initial).Advancement!.Version.Should().Be(2);
        BuildRules.Facts(initial).Advancement!.AbilityIncreases.Should().BeEmpty();

        var character = Character.Create(Guid.NewGuid(), "Synthetic", new CharacterBuild(rules, binding, initial));
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entryId, 4, [Fixed(2), Fixed(3), Fixed(4)]), TestEditAcceptance.Candidate, provider);
        var saved = character.Build!.Composition;
        var advancement = BuildRules.Facts(saved).Advancement!;
        advancement.Entries.Single().ClassLevel.Should().Be(4);
        advancement.HitPointGains.Should().HaveCount(4);
        var options = provider.ReadFixedGainOptions(saved, entryId, 6);
        options.Should().NotBeNull();
        options!.RequiredNewGains.Select(gain => gain.ClassLevel).Should().Equal(5, 6);
        options.RequiredNewGains.Should().OnlyContain(gain => gain.RawInput == 6);
        provider.ReadFixedGainOptions(saved, Guid.NewGuid(), 6).Should().BeNull();
        var roundTrip = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize((CharacterComposition)saved));
        rules.Validate(roundTrip);
        provider.ValidatePersistedComposition(roundTrip);
        BuildRules.Facts(roundTrip).Advancement.Should().BeEquivalentTo(CurrentVersion(advancement));

        var numeric = new FighterAdvancementFacts.AbilityIncreaseDecision(entryId.ToString("D"),
            ["srd521:class:fighter", "class-level:4"], "advancement",
            "synthetic:general-feat:asi", "ability-increase", [new("srd521:ability:constitution", 2)]);
        FighterAdvancementFacts WithNumeric(FighterAdvancementFacts.AbilityIncreaseDecision decision)
            => new(2, advancement.Entries, [], advancement.HitPointGains, [decision]);
        provider.ValidatePersistedComposition(WithAdvancement(saved, WithNumeric(numeric)));
        Action forgedChild = () => provider.ValidatePersistedComposition(
            WithAdvancement(saved, WithNumeric(numeric with { ChildDecisionId = "forged" })));
        forgedChild.Should().Throw<InvalidSavedBuildCompositionException>();

        Action wrongDigest = () => new CharacterAdvancementCapabilityProvider(key, new string('A', 64), declaration, pack);
        wrongDigest.Should().Throw<CompositionContentValidatorConfigurationException>();
        Action missingPack = () => new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256, declaration);
        missingPack.Should().Throw<InvalidOperationException>();
        new Ruleset().Validate(binding, roundTrip);
        Action wrongBinding = () => new Ruleset().Validate(
            new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default"), roundTrip);
        wrongBinding.Should().Throw<InvalidSavedBuildCompositionException>();
        Action wrongFactsVersion = () => provider.ValidatePersistedComposition(WithAdvancement(
            saved, new FighterAdvancementFacts(1, advancement.Entries, [], advancement.HitPointGains)));
        wrongFactsVersion.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void SyntheticSuccessorRestoredNumericIntentKeepsNewHitPointGainPendingUntilModifierIsKnown()
    {
        var pack = ReadSyntheticSuccessorPack();
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Synthetic", new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entryId, 4, [Fixed(2), Fixed(3), Fixed(4)]), TestEditAcceptance.Candidate, provider);
        var levelFour = character.Build!.Composition;
        var original = BuildRules.Facts(levelFour).Advancement!;
        var path = new[] { "srd521:class:fighter", "class-level:4" };
        var choice = new FighterAdvancementFacts.ClassChoice(entryId.ToString("D"), path, "advancement",
            ["synthetic:general-feat:asi"]);
        var numeric = new FighterAdvancementFacts.AbilityIncreaseDecision(entryId.ToString("D"), path, "advancement",
            "synthetic:general-feat:asi", "ability-increase", [new("srd521:ability:constitution", 2)]);
        var retained = new FighterAdvancementFacts(2, original.Entries, [choice], original.HitPointGains, [numeric]);
        var reduced = provider.Apply(WithAdvancement(levelFour, retained), new FighterLevelCommand(entryId, 3, []));
        var restored = provider.Apply(reduced, new FighterLevelCommand(entryId, 5, [Fixed(5)]));
        var restoredFacts = BuildRules.Facts(restored).Advancement!;
        restoredFacts.HitPointGains.Single(gain => gain.ClassLevel == 5).State
            .Should().Be(FighterAdvancementFacts.HitPointGainState.Pending);
        restoredFacts.AbilityIncreases.Should().ContainSingle().Which.Should().BeEquivalentTo(numeric);
        var reconciled = provider.Reconcile(restored, restored, new(CompositionEditKind.AbilityInput, null, TestEditAcceptance.Candidate));
        BuildRules.Facts(reconciled).Advancement!.HitPointGains.Single(gain => gain.ClassLevel == 5).State
            .Should().Be(FighterAdvancementFacts.HitPointGainState.Pending);

        var replaced = new FighterAdvancementFacts(2, restoredFacts.Entries,
            [choice with { Answers = ["srd521:origin-feat:alert"] }], restoredFacts.HitPointGains, [numeric]);
        var resolved = provider.Apply(WithAdvancement(restored, replaced), new FighterLevelCommand(entryId, 5, []));
        var gain = BuildRules.Facts(resolved).Advancement!.HitPointGains.Single(gain => gain.ClassLevel == 5);
        gain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        gain.ConstitutionModifierAtGain.Should().NotBeNull();
        BuildRules.Facts(resolved).Advancement!.AbilityIncreases.Should().ContainSingle();
    }

    [TestMethod]
    public async Task SuccessorSheetCacheUsesCurrentGainsBeforeAndAfterPersistedUpcast()
    {
        var pack = ReadSyntheticSuccessorPack();
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var provider = new CharacterAdvancementCapabilityProvider(
            new("DND5E5", binding.PackId, binding.PackVersion, binding.CharacterElementId, "character-advancement", 1),
            pack.RawPackSha256, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Synthetic", new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var calculator = new DndCharacterSheetCalculation();
        var firstSheet = await calculator.CalculateAsync(rules, character.Build!.Composition);
        firstSheet.Should().NotBeNull();
        firstSheet!.Statistics.Single(statistic => statistic.Id == "hit-points").Value.Should().Be(11);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entryId, 2, [Fixed(2)]), TestEditAcceptance.Candidate, provider);
        var composition = (CharacterComposition)character.Build!.Composition;
        var facts = BuildRules.Facts(composition);
        var gains = facts.Advancement!.HitPointGains.Select(gain => gain.GainId).ToArray();
        gains.Should().HaveCount(2);
        var reopened = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize(composition));
        BuildRules.Facts(reopened).Advancement!.Version.Should().Be(4);
        foreach (var snapshot in new ICharacterComposition[] { composition, reopened })
        {
            var sheet = await calculator.CalculateAsync(rules, snapshot);
            sheet.Should().NotBeNull();
            var hitPoints = sheet!.Statistics.Single(statistic => statistic.Id == "hit-points");
            hitPoints.Value.Should().Be(18);
            hitPoints.Sources.Should().Contain(gains);
            sheet.Entries.Should().Contain(entry => entry.Id.EndsWith("/sheet/action-surge", StringComparison.Ordinal));
        }

        var withoutConstitution = new CharacterComposition(composition.Build, new BuildFacts(
            facts.Choices, facts.Inputs.Where(input => input.Key != "constitution")
                .ToDictionary(input => input.Key, input => input.Value, StringComparer.Ordinal),
            facts.Receipts, facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
            facts.SourceIds, facts.Advancement, facts.WieldIntents));
        (await calculator.CalculateAsync(rules, withoutConstitution)).Should().BeNull();
    }

    [TestMethod]
    public void FixedGains_RetainIdentityAcrossPendingConstitutionReductionAndRestoration()
    {
        var lifecycle = CreateLifecycle();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.Empty,
            Guid.Parse("11111111-1111-4111-8111-111111111111"), "srd521:character:default/class", null);
        started.HitPointGains.Should().ContainSingle(gain =>
            gain.Role == FighterAdvancementFacts.HitPointGainRole.PrimaryStarting
            && gain.Method == FighterAdvancementFacts.HitPointGainMethod.Starting
            && gain.RawInput == 10
            && gain.State == FighterAdvancementFacts.HitPointGainState.Pending
            && !gain.AcceptedBase.HasValue
            && !gain.ConstitutionModifierAtGain.HasValue);

        var levelThree = lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 3,
            [Fixed(2), Fixed(3)], null);
        var levelThreeGainId = levelThree.HitPointGains.Single(gain => gain.ClassLevel == 3).GainId;
        lifecycle.ProjectHitPoints(levelThree, null).MaximumHitPoints.Should().BeNull();

        var lowered = lifecycle.SetFighterLevel(levelThree, started.Entries[0].EntryId, 2, [], 2);
        var levelOne = lowered.HitPointGains.Single(gain => gain.ClassLevel == 1);
        var levelTwo = lowered.HitPointGains.Single(gain => gain.ClassLevel == 2);
        var dormantLevelThree = lowered.HitPointGains.Single(gain => gain.ClassLevel == 3);
        levelOne.AcceptedBase.Should().Be(12);
        levelTwo.AcceptedBase.Should().Be(8);
        dormantLevelThree.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Pending);
        lifecycle.ProjectHitPoints(lowered, 2).MaximumHitPoints.Should().Be(20);
        lifecycle.ProjectHitPoints(lowered, null).MaximumHitPoints.Should().BeNull();

        var changedConstitution = lifecycle.SetFighterLevel(lowered, started.Entries[0].EntryId, 2, [], 3);
        changedConstitution.HitPointGains.Single(gain => gain.ClassLevel == 1).AcceptedBase.Should().Be(12);
        changedConstitution.HitPointGains.Single(gain => gain.ClassLevel == 2).AcceptedBase.Should().Be(8);
        lifecycle.ProjectHitPoints(changedConstitution, 3).MaximumHitPoints.Should().Be(22);

        var restored = lifecycle.SetFighterLevel(changedConstitution, started.Entries[0].EntryId, 3, [], 3);
        var restoredLevelThree = restored.HitPointGains.Single(gain => gain.ClassLevel == 3);
        restoredLevelThree.GainId.Should().Be(levelThreeGainId);
        restoredLevelThree.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        restoredLevelThree.ConstitutionModifierAtGain.Should().Be(3);
        restoredLevelThree.AcceptedBase.Should().Be(9);
        lifecycle.ProjectHitPoints(restored, 3).MaximumHitPoints.Should().Be(31);

        var unresolvedCurrentConstitution = lifecycle.SetFighterLevel(restored, started.Entries[0].EntryId, 3, [], null);
        unresolvedCurrentConstitution.HitPointGains.Should().Equal(restored.HitPointGains);
        lifecycle.ProjectHitPoints(unresolvedCurrentConstitution, null).MaximumHitPoints.Should().BeNull();
    }

    [TestMethod]
    public void CapabilityLevelEditRetainsPendingGainsAndRestoresTheirIdentities()
    {
        var pack = ReadF05Pack();
        var rules = new BuildRules(pack, _f05Binding);
        var provider = new CharacterAdvancementCapabilityProvider(
            new("DND5E5", "srd-5.2.1-f05", "1.0.0", "srd521:character:default", "character-advancement", 1),
            "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D",
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var unresolved = rules.ChangeAbilityGeneration(rules.Initialize(_f05Binding), "physical-dice", false);
        var character = Character.Create(Guid.NewGuid(), "Fighter", new CharacterBuild(rules, _f05Binding, unresolved));
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entry = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries[0].EntryId);
        var before = character.Build;

        Action missingGain = () => character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entry, 3, [Fixed(2)]), TestEditAcceptance.Candidate, provider);
        missingGain.Should().Throw<FighterLevelEditException>().Which.Kind
            .Should().Be(FighterLevelEditException.FailureKind.InvalidInput);
        character.Build.Should().BeSameAs(before);
        Action unsupportedMethod = () => character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entry, 2, [new(2, (FighterAdvancementFacts.HitPointGainMethod)99)]), TestEditAcceptance.Candidate, provider);
        unsupportedMethod.Should().Throw<FighterLevelEditException>().Which.Kind
            .Should().Be(FighterLevelEditException.FailureKind.InvalidInput);
        character.Build.Should().BeSameAs(before);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entry, 3, [Fixed(2), Fixed(3)]), TestEditAcceptance.Candidate, provider);
        var advanced = BuildRules.Facts(character.Build!.Composition).Advancement!;
        advanced.Entries[0].ClassLevel.Should().Be(3);
        advanced.HitPointGains.Should().OnlyContain(gain => gain.State == FighterAdvancementFacts.HitPointGainState.Pending);
        var thirdGain = advanced.HitPointGains.Single(gain => gain.ClassLevel == 3).GainId;

        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 2, []), TestEditAcceptance.Candidate, provider);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 3, []), TestEditAcceptance.Candidate, provider);
        var restored = BuildRules.Facts(character.Build!.Composition).Advancement!;
        restored.Entries[0].ClassLevel.Should().Be(3);
        restored.HitPointGains.Single(gain => gain.ClassLevel == 3).GainId.Should().Be(thirdGain);
        restored.HitPointGains.Should().HaveCount(3);

        character.AssignAbilityScores(rules, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 14, ["constitution"] = 14,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        }, TestEditAcceptance.Candidate, provider);
        var resolved = BuildRules.Facts(character.Build!.Composition).Advancement!;
        resolved.HitPointGains.Select(gain => gain.AcceptedBase).Should().Equal(12, 8, 8);
        resolved.HitPointGains.Single(gain => gain.ClassLevel == 3).GainId.Should().Be(thirdGain);

        var savedBuild = character.Build;
        Action wrongEntry = () => character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(Guid.NewGuid(), 3, []), TestEditAcceptance.Candidate, provider);
        wrongEntry.Should().Throw<FighterLevelEditException>().Which.Kind
            .Should().Be(FighterLevelEditException.FailureKind.EntryUnavailable);
        character.Build.Should().BeSameAs(savedBuild);
    }

    [TestMethod]
    public void FixedGains_UseHistoricalConstitutionAndCurrentAdjustmentsForEachGain()
    {
        var lifecycle = CreateLifecycle();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.Empty,
            Guid.Parse("12121212-1212-4212-8212-121212121212"), "srd521:character:default/class", -2);
        var levelTwo = lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 2, [Fixed(2)], -2);

        levelTwo.HitPointGains.Single(gain => gain.Role == FighterAdvancementFacts.HitPointGainRole.PrimaryStarting)
            .AcceptedBase.Should().Be(8);
        levelTwo.HitPointGains.Single(gain => gain.ClassLevel == 2).AcceptedBase.Should().Be(4);
        lifecycle.ProjectHitPoints(levelTwo, -2).MaximumHitPoints.Should().Be(12);
        var lowerCurrentConstitution = lifecycle.ProjectHitPoints(levelTwo, -4);
        lowerCurrentConstitution.Gains.Where(gain => gain.IsActive)
            .Select(gain => gain.CurrentConstitutionAdjustment).Should().Equal(-2, -2);
        lowerCurrentConstitution.MaximumHitPoints.Should().Be(8);
    }

    [TestMethod]
    public void FixedGainLevelEdit_IsIdempotentAndRejectsMissingOrUnsupportedIntent()
    {
        var lifecycle = CreateLifecycle();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.Empty,
            Guid.Parse("22222222-2222-4222-8222-222222222222"), "srd521:character:default/class", 0);

        var missingIntent = () => lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 2, [], 0);
        missingIntent.Should().Throw<ArgumentException>();

        var rolledIntent = () => lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 2,
            [new(2, (FighterAdvancementFacts.HitPointGainMethod)99)], 0);
        rolledIntent.Should().Throw<ArgumentException>();

        var accepted = lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 2, [Fixed(2)], 0);
        var replay = lifecycle.SetFighterLevel(accepted, started.Entries[0].EntryId, 2, [], 0);
        replay.HitPointGains.Select(gain => gain.GainId).Should()
            .Equal(accepted.HitPointGains.Select(gain => gain.GainId));
        replay.HitPointGains.Should().Equal(accepted.HitPointGains);
        lifecycle.ProjectHitPoints(accepted, 0).MaximumHitPoints.Should().Be(16);
    }

    [TestMethod]
    public void ClassChoices_RevalidateToDormantAndReturnWithoutReplacingIntent()
    {
        var lifecycle = CreateLifecycle();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.Empty,
            Guid.Parse("33333333-3333-4333-8333-333333333333"), "srd521:character:default/class", 2);
        var subclassChoice = new FighterAdvancementFacts.ClassChoice(
            started.Entries[0].EntryId,
            ["srd521:class:fighter", "class-level:3"],
            "subclass",
            ["srd521:subclass:champion"]);
        var withChoice = new FighterAdvancementFacts(1, started.Entries, [subclassChoice], started.HitPointGains);
        lifecycle.RevalidateClassChoices(withChoice).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);

        var levelThree = lifecycle.SetFighterLevel(withChoice, started.Entries[0].EntryId, 3,
            [Fixed(2), Fixed(3)], 2);
        lifecycle.RevalidateClassChoices(levelThree).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Unverified);
        var lowered = lifecycle.SetFighterLevel(levelThree, started.Entries[0].EntryId, 2, [], 2);
        lifecycle.RevalidateClassChoices(lowered).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);
        var restored = lifecycle.SetFighterLevel(lowered, started.Entries[0].EntryId, 3, [], 2);
        var revalidated = lifecycle.RevalidateClassChoices(restored).Single();
        revalidated.State.Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Unverified);
        revalidated.Reasons.Should().NotBeEmpty();
        revalidated.Choice.Answers.Should().Equal("srd521:subclass:champion");

        var featureChoice = new FighterAdvancementFacts.ClassChoice(
            started.Entries[0].EntryId,
            ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"],
            "fighting-style",
            ["srd521:fighting-style:defense"]);
        var withoutSubclass = new FighterAdvancementFacts(
            1, started.Entries, [featureChoice], started.HitPointGains);
        lifecycle.RevalidateClassChoices(withoutSubclass).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);

        var levelSeven = lifecycle.SetFighterLevel(restored, started.Entries[0].EntryId, 7,
            Enumerable.Range(4, 4).Select(Fixed).ToArray(), 2);
        var withFeatureChoice = new FighterAdvancementFacts(
            1, levelSeven.Entries, [subclassChoice, featureChoice], levelSeven.HitPointGains);
        lifecycle.RevalidateClassChoices(withFeatureChoice).Single(choice => choice.Choice.DecisionId == "fighting-style")
            .State.Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Unverified);
        var withoutSubclassChoice = new FighterAdvancementFacts(
            1, levelSeven.Entries, [featureChoice], levelSeven.HitPointGains);
        lifecycle.RevalidateClassChoices(withoutSubclassChoice).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);
    }

    [TestMethod]
    public void ClassChoiceProjection_FailsClosedForUnqualifiedOrUnresolvedAnswers()
    {
        var lifecycle = CreateLifecycle();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.Empty,
            Guid.Parse("34343434-3434-4343-8343-343434343434"), "srd521:character:default/class", 2);
        var levelSeven = lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 7,
            Enumerable.Range(2, 6).Select(Fixed).ToArray(), 2);
        var choices = new[]
        {
            new FighterAdvancementFacts.ClassChoice(
                started.Entries[0].EntryId,
                ["srd521:class:fighter", "class-level:3"],
                "subclass",
                ["srd521:subclass:champion"]),
            new FighterAdvancementFacts.ClassChoice(
                started.Entries[0].EntryId,
                ["srd521:class:fighter", "class-level:4"],
                "advancement",
                ["srd521:origin-feat:alert", "srd521:origin-feat:savage-attacker"]),
            new FighterAdvancementFacts.ClassChoice(
                started.Entries[0].EntryId,
                ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"],
                "fighting-style",
                ["srd521:fighting-style:defense"])
        };
        var facts = new FighterAdvancementFacts(1, levelSeven.Entries, choices, levelSeven.HitPointGains);

        var projections = lifecycle.RevalidateClassChoices(facts);

        projections.Should().HaveCount(3);
        projections.Should().OnlyContain(choice =>
            choice.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
            && choice.Reasons.Count > 0);
        projections.Should().NotContain(choice => choice.State == FighterAdvancementLifecycle.ClassChoiceState.Active);
        projections.Select(choice => choice.Choice.Answers).Should().BeEquivalentTo(
            choices.Select(choice => choice.Answers));
    }

    [TestMethod]
    public void SyntheticSelectionCapacity_SeparatesReferenceEligibilityCapacityAndContribution()
    {
        var subclassLevels = new[]
        {
            new FighterAdvancementProperty.SubclassLevelDeclaration(
                7, ["synthetic:feature:seven"],
                new FighterAdvancementProperty.SubclassChoiceDeclaration("synthetic-choice", 2)),
            new FighterAdvancementProperty.SubclassLevelDeclaration(
                10, ["synthetic:feature:ten"],
                new FighterAdvancementProperty.SubclassChoiceDeclaration("synthetic-choice", 1))
        };
        var classLevels = Enumerable.Range(1, 20)
            .Select(level => new FighterAdvancementProperty.FighterClassLevelDeclaration(
                level, [],
                level == 3 ? "synthetic:subclass" : null,
                null, null, 0, 0, null, null, null))
            .ToArray();
        var advancement = new FighterAdvancementProperty(
            10,
            new FighterAdvancementProperty.AbilityScoreImprovementDeclaration(
                "general", true, 20,
                [
                    new FighterAdvancementProperty.AbilityIncreaseChoice(1, 2, false),
                    new FighterAdvancementProperty.AbilityIncreaseChoice(2, 1, true)
                ]),
            classLevels,
            [
                new FighterAdvancementProperty.SubclassAdvancementDeclaration(
                    "synthetic:subclass", 3, subclassLevels)
            ]);
        var underfilledChoice = new FighterAdvancementFacts.ClassChoice(
            "11111111-1111-4111-8111-111111111111",
            ["srd521:class:fighter", "synthetic:subclass", "subclass-level:7"],
            "synthetic-choice",
            ["synthetic:answer:one"]);
        var overCapacityChoice = new FighterAdvancementFacts.ClassChoice(
            "11111111-1111-4111-8111-111111111111",
            ["srd521:class:fighter", "synthetic:subclass", "subclass-level:10"],
            "synthetic-choice",
            ["synthetic:answer:one", "synthetic:answer:two"]);

        var declaredCount = FighterAdvancementLifecycle.ResolveDeclaredSelectionCount(
            advancement, underfilledChoice);
        declaredCount.Should().Be(2);
        var overCapacityDeclaredCount = FighterAdvancementLifecycle.ResolveDeclaredSelectionCount(
            advancement, overCapacityChoice);
        overCapacityDeclaredCount.Should().Be(1);

        var underfilled = FighterAdvancementLifecycle.ProjectSelectionCapacity(
            declaredCount, underfilledChoice.Answers.Count)!;
        underfilled.RemainingCount.Should().Be(1);
        underfilled.ExcessCount.Should().Be(0);
        FighterAdvancementLifecycle.ProjectContributingAnswerIds(
            FighterAdvancementLifecycle.ClassChoiceState.Active,
            underfilled,
            underfilledChoice.Answers,
            ["synthetic:answer:one"])
            .Should().Equal("synthetic:answer:one");

        var syntheticOneSlotOverCapacity = FighterAdvancementLifecycle.ProjectSelectionCapacity(
            overCapacityDeclaredCount, overCapacityChoice.Answers.Count)!;
        syntheticOneSlotOverCapacity.ExcessCount.Should().Be(1);
        FighterAdvancementLifecycle.ProjectContributingAnswerIds(
            FighterAdvancementLifecycle.ClassChoiceState.Active,
            syntheticOneSlotOverCapacity,
            overCapacityChoice.Answers,
            overCapacityChoice.Answers)
            .Should().BeEmpty();

        foreach (var state in new[]
        {
            FighterAdvancementLifecycle.ClassChoiceState.Dormant,
            FighterAdvancementLifecycle.ClassChoiceState.Invalid,
            FighterAdvancementLifecycle.ClassChoiceState.Unverified
        })
        {
            FighterAdvancementLifecycle.ProjectContributingAnswerIds(
                state,
                underfilled,
                underfilledChoice.Answers,
                underfilledChoice.Answers)
                .Should().BeEmpty();
        }

        FighterAdvancementLifecycle.ProjectContributingAnswerIds(
            FighterAdvancementLifecycle.ClassChoiceState.Active,
            null,
            underfilledChoice.Answers,
            underfilledChoice.Answers)
            .Should().BeEmpty();
    }

    [TestMethod]
    public void MalformedChoiceReference_ProjectsInvalidInsteadOfThrowingFromRevalidation()
    {
        var lifecycle = CreateLifecycle();
        var started = lifecycle.StartFighter(FighterAdvancementFacts.Empty,
            Guid.Parse("56565656-5656-4656-8656-565656565656"),
            "srd521:character:default/class", 2);
        var malformed = new FighterAdvancementFacts.ClassChoice(
            started.Entries[0].EntryId,
            ["srd521:class:fighter", "class-level:04"],
            "advancement",
            ["srd521:origin-feat:alert"]);
        var facts = new FighterAdvancementFacts(
            1, started.Entries, [malformed], started.HitPointGains);

        var projection = lifecycle.RevalidateClassChoices(facts).Should().ContainSingle().Which;

        projection.State.Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Invalid);
        projection.Capacity.Should().BeNull();
        projection.ContributingAnswerIds.Should().BeEmpty();
    }

    [TestMethod]
    public void CapabilityReconciliation_ResolvesPendingGainOnlyOnAnExplicitRealConstitutionEdit()
    {
        var pack = ReadF05Pack();
        var rules = new BuildRules(pack, _f05Binding);
        var physical = rules.ChangeAbilityGeneration(rules.Initialize(_f05Binding), "physical-dice", false);
        physical = rules.RecordChoice(physical, "srd521:character:default/class", ["srd521:class:fighter"]);
        var facts = BuildRules.Facts(physical);
        var lifecycle = CreateLifecycle(pack);
        var advancement = lifecycle.StartFighter(facts.Advancement!,
            Guid.Parse("77777777-7777-4777-8777-777777777777"), "srd521:character:default/class", null);
        var before = WithAdvancement(physical, advancement);
        var provider = new CharacterAdvancementCapabilityProvider(
            new CharacterCapabilityKey(
                "DND5E5", "srd-5.2.1-f05", "1.0.0",
                "srd521:character:default", "character-advancement", 1),
            "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D",
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!,
            pack);

        var unresolved = (CharacterComposition)provider.Reconcile(before, before,
            new(CompositionEditKind.AbilityInput, null, TestEditAcceptance.Candidate));
        BuildRules.Facts(unresolved).Advancement!.HitPointGains.Single().State
            .Should().Be(FighterAdvancementFacts.HitPointGainState.Pending);

        var assigned = rules.AssignAbilities(before, new Dictionary<string, int>
        {
            ["strength"] = 15,
            ["dexterity"] = 14,
            ["constitution"] = 14,
            ["intelligence"] = 12,
            ["wisdom"] = 10,
            ["charisma"] = 8
        });
        var resolved = (CharacterComposition)provider.Reconcile(before, assigned,
            new(CompositionEditKind.AbilityInput, null, TestEditAcceptance.Candidate));
        var accepted = BuildRules.Facts(resolved).Advancement!.HitPointGains.Single();
        accepted.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        accepted.ConstitutionModifierAtGain.Should().Be(2);
        accepted.AcceptedBase.Should().Be(12);
    }

    [TestMethod]
    public void BuildRulesReconstructionPaths_PreserveUnrelatedAdvancementFacts()
    {
        var pack = ReadF05Pack();
        var rules = new BuildRules(pack, _f05Binding);
        var initialized = rules.Initialize(_f05Binding).Should().BeOfType<CharacterComposition>().Subject;
        var lifecycle = CreateLifecycle(pack);
        var started = lifecycle.StartFighter(BuildRules.Facts(initialized).Advancement!,
            Guid.Parse("44444444-4444-4444-8444-444444444444"), "srd521:character:default/class", null);
        var advanced = lifecycle.SetFighterLevel(started, started.Entries[0].EntryId, 2, [Fixed(2)], null);
        var facts = BuildRules.Facts(initialized);
        var candidate = new CharacterComposition(initialized.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advanced));

        var copies = new[]
        {
            rules.SetSourceRestrictions(candidate, ["source:srd-5.2.1"]),
            rules.AssignAbilities(candidate, facts.Inputs),
            rules.ChangeAbilityGeneration(candidate, "physical-dice", false),
            rules.Equip(candidate, null, null)
        };
        foreach (var copy in copies)
        {
            BuildRules.Facts(copy).Advancement.Should().BeEquivalentTo(advanced);
        }

        rules.View(candidate).Selections.Select(selection => selection.Id)
            .Should().Contain("srd521:character:default/languages");
        var languageSelection = rules.View(candidate).Selections
            .Single(selection => selection.Id == "srd521:character:default/languages");
        var choiceCopy = rules.RecordChoice(candidate, languageSelection.Id, ["srd521:language:dwarvish"]);
        BuildRules.Facts(choiceCopy).Advancement.Should().BeEquivalentTo(advanced);

        var fighterSelected = rules.RecordChoice(candidate, "srd521:character:default/class", ["srd521:class:fighter"]);
        var equipmentSelection = rules.View(fighterSelected).Selections
            .Single(selection => selection.IsPackage);
        var package = equipmentSelection.CandidateResults
            .First(candidateResult => candidateResult.Eligibility.State.ToString() == "Eligible");
        var packageSelected = rules.RecordChoice(fighterSelected, equipmentSelection.Id, [package.Element.Id]);
        var claimed = rules.ClaimEquipment(packageSelected, equipmentSelection.Id);
        BuildRules.Facts(claimed).Advancement.Should().BeEquivalentTo(advanced);

        var json = JsonSerializer.Serialize(candidate);
        var reopened = (CharacterComposition)new Ruleset().DeserializePersistedComposition(json);
        BuildRules.Facts(reopened).Advancement.Should().BeEquivalentTo(CurrentVersion(advanced));
        rules.View(reopened);
        BuildRules.Facts(reopened).Advancement.Should().BeEquivalentTo(CurrentVersion(advanced));
    }

    [TestMethod]
    public void CharacterReplaceBuild_UsesBuildPolicyValidationAndPreservesAdvancementFacts()
    {
        var pack = ReadF05Pack();
        var rules = new BuildRules(pack, _f05Binding);
        var initialized = rules.Initialize(_f05Binding);
        var advancement = BuildRules.Facts(initialized).Advancement!;
        var character = Character.Create(
            Guid.NewGuid(), "F05 validation", new(new Ruleset(), _f05Binding, initialized));

        character.SetSourceRestrictions(rules, ["source:srd-5.2.1"], TestEditAcceptance.Candidate);

        BuildRules.Facts(character.Build!.Composition).Advancement.Should()
            .BeEquivalentTo(advancement);
    }

    private static FighterAdvancementLifecycle CreateLifecycle(ContentPack? pack = null)
    {
        pack ??= ReadF05Pack();
        var advancement = pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!;
        return new FighterAdvancementLifecycle(pack, advancement);
    }

    private static FighterAdvancementLifecycle.FixedGainIntent Fixed(int level)
    {
        return new(level, FighterAdvancementFacts.HitPointGainMethod.Fixed);
    }

    private static FighterAdvancementFacts CurrentVersion(FighterAdvancementFacts facts)
    {
        return new(4, facts.Entries, facts.ClassChoices, facts.HitPointGains,
                facts.AbilityIncreases ?? Array.Empty<FighterAdvancementFacts.AbilityIncreaseDecision>());
    }

    private static CharacterComposition WithAdvancement(
        ICharacterComposition composition,
        FighterAdvancementFacts advancement)
    {
        var dnd = composition.Should().BeOfType<CharacterComposition>().Subject;
        var facts = BuildRules.Facts(dnd);
        return new(dnd.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
    }

    private static ContentPack ReadF05Pack()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json")!;
        using var reader = new StreamReader(stream);
        var contentReader = new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
        var document = contentReader.Read(reader.ReadToEnd());
        return new ContentPackInterpreter().Interpret(document);
    }

    private static ContentPack ReadSyntheticSuccessorPack()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json")!;
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd()
            .Replace("\"version\": \"1.0.0\"", "\"version\": \"1.1.0\"", StringComparison.Ordinal)
            .Replace(
                "    { \"id\": \"srd521:origin-feat:alert\"",
                "    { \"id\": \"synthetic:general-feat:asi\", \"name\": \"Synthetic ASI\", \"type\": \"general-feat\", \"ruleset\": \"DND5E5\", \"source\": \"source:srd-5.2.1\", \"rules\": [], \"properties\": [{ \"kind\": \"feat-definition\", \"category\": \"general\", \"repeatability\": {\"kind\": \"repeatable\"}, \"prerequisite\": {\"kind\": \"none\"}, \"abilityIncrease\": {\"id\": \"ability-increase\", \"maximum\": 20, \"abilityIds\": [\"srd521:ability:strength\", \"srd521:ability:constitution\"], \"options\": [{\"count\": 1, \"amount\": 2}, {\"count\": 2, \"amount\": 1}]}, \"effects\": [] }] },\n    { \"id\": \"srd521:origin-feat:alert\"",
                StringComparison.Ordinal);
        var contentReader = new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
        return new ContentPackInterpreter().Interpret(contentReader.Read(json));
    }
}
