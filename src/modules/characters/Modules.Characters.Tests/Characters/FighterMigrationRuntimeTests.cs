using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterMigrationRuntimeTests
{
    private const string _root = "srd521:character:default";
    private const string _fighter = "srd521:class:fighter";
    private const string _source = "source:srd-5.2.1";

    [TestMethod]
    public void FirstEligibleCandidate_ResolvesOnlyInReconcile_WithExactIdentity_WithoutMutatingBefore()
    {
        // arrange
        var (rules, provider, before) = Fixture([]);
        var baseline = BuildRules.Facts(before).Advancement!.MigrationBaseline!;
        var identity = EditAcceptanceCandidate.Create(Guid.NewGuid(), 7);

        // act
        var candidate = rules.AssignAbilities(before, new Dictionary<string, int> { ["constitution"] = 14 });
        rules.Validate(candidate); // Temporary eligibility must not be mistaken for a persisted invariant failure.
        var reconciled = provider.Reconcile(before, candidate, new(CompositionEditKind.AbilityInput, null, identity));

        // assert
        BuildRules.Facts(before).Inputs.Should().BeEmpty();
        BuildRules.Facts(candidate).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        var resolved = BuildRules.Facts(reconciled).Advancement!;
        resolved.MigrationBaseline!.EntryId.Should().Be(baseline.EntryId);
        resolved.MigrationBaseline.BaselineId.Should().Be(baseline.BaselineId);
        resolved.MigrationBaseline.Approval.Should().Be(baseline.Approval);
        resolved.MigrationBaseline.Resolution!.OperationId.Should().Be(identity.OperationId);
        resolved.MigrationBaseline.Resolution.Revision.Should().Be(8);
        resolved.MigrationBaseline.Resolution.BaselineBase.Should().Be(12);
        resolved.MigrationBaseline.Resolution.ConstitutionInput.Should().Be(14);
        resolved.MigrationBaseline.Resolution.ActiveSources.Should().Equal(_source);
        resolved.HitPointGains.Should().BeEmpty();
        rules.View(reconciled).Statistics.Single(statistic => statistic.Id == "hit-points").Value.Should().Be(12);
        Action overdue = () => provider.ValidateAdvancementBuild(candidate);
        overdue.Should().Throw<InvalidSavedBuildCompositionException>();
        AssertPersistedRoundTrip(reconciled);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RootAndSourceRemoval_RetainSameBaseline_AndRestoreWithoutNewGains(bool removeSource)
    {
        // arrange
        var (rules, provider, before) = Fixture(["srd521:mastery:flail", "srd521:mastery:javelin"]);
        before = provider.Reconcile(before,
            rules.AssignAbilities(before, new Dictionary<string, int> { ["constitution"] = 14 }),
            Context(CompositionEditKind.AbilityInput, 7));
        var original = BuildRules.Facts(before).Advancement!;

        // act
        var candidate = removeSource ? rules.SetSourceRestrictions(before, [])
            : rules.RecordChoice(before, $"{_root}/class", []);
        var inactive = provider.Reconcile(before, candidate,
            Context(removeSource ? CompositionEditKind.SourceRestriction : CompositionEditKind.Choice, 8,
                removeSource ? null : $"{_root}/class"));
        var restore = removeSource ? rules.SetSourceRestrictions(inactive, [_source])
            : rules.RecordChoice(inactive, $"{_root}/class", [_fighter]);
        var restored = provider.Reconcile(inactive, restore,
            Context(removeSource ? CompositionEditKind.SourceRestriction : CompositionEditKind.Choice, 9,
                removeSource ? null : $"{_root}/class"));

        // assert
        var dormant = BuildRules.Facts(inactive).Advancement!;
        dormant.Entries.Single().Active.Should().BeFalse();
        dormant.MigrationBaseline!.HasSameProvenance(original.MigrationBaseline!).Should().BeTrue();
        rules.View(inactive).Statistics.SingleOrDefault(statistic => statistic.Id == "hit-points")?.Value.Should().BeNull();
        var active = BuildRules.Facts(restored).Advancement!;
        active.Entries.Single().Should().Be(original.Entries.Single());
        active.MigrationBaseline!.HasSameProvenance(original.MigrationBaseline!).Should().BeTrue();
        active.ClassChoices.Single().Answers.Should().Equal("srd521:mastery:flail", "srd521:mastery:javelin");
        active.HitPointGains.Should().BeEmpty();
        rules.View(restored).Statistics.Single(statistic => statistic.Id == "hit-points").Value.Should().Be(12);
    }

    [TestMethod]
    public void PendingInactiveWithActualInput_ResolvesOnSourceRestore_NotDuringApply()
    {
        // arrange
        var (rules, provider, before) = Fixture([], inactive: true);
        var withInput = provider.Reconcile(before,
            rules.AssignAbilities(before, new Dictionary<string, int> { ["constitution"] = 14 }),
            Context(CompositionEditKind.AbilityInput, 7));
        BuildRules.Facts(withInput).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        var identity = EditAcceptanceCandidate.Create(Guid.NewGuid(), 8);

        // act
        var candidate = rules.SetSourceRestrictions(withInput, [_source]);
        var restored = provider.Reconcile(withInput, candidate, new(CompositionEditKind.SourceRestriction, null, identity));

        // assert
        BuildRules.Facts(candidate).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        var facts = BuildRules.Facts(restored).Advancement!;
        facts.MigrationBaseline!.Resolution!.OperationId.Should().Be(identity.OperationId);
        facts.MigrationBaseline.Resolution.Revision.Should().Be(9);
        facts.MigrationBaseline.Resolution.BaselineBase.Should().Be(12);
        facts.Entries.Single().Active.Should().BeTrue();
        facts.HitPointGains.Should().BeEmpty();
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void Mastery_AbsentEmptyOrdered_AndClearDoesNotResurrect(int state)
    {
        // arrange
        IReadOnlyList<string>? answers = state switch
        {
            0 => null, 1 => [], _ => ["srd521:mastery:javelin", "srd521:mastery:flail"]
        };
        var (rules, provider, before) = Fixture(answers);
        var advancement = BuildRules.Facts(before).Advancement!;
        var baseline = advancement.MigrationBaseline!;
        var selection = baseline.Approval.TargetMasterySelectionId;
        var codec = FighterMigratedFactsJson.Read(FighterMigratedFactsJson.Write(advancement, new()), new());
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(advancement, codec).Should().BeTrue();
        if (answers is null)
        {
            advancement.ClassChoices.Should().BeEmpty();
            var activeView = rules.View(before);
            var mastery = activeView.Selections.Single(item => item.Id == selection);
            mastery.Answers.Should().BeEmpty();
            mastery.Count.Should().Be(3);
            activeView.CompletionIssues.Should().Contain(issue => issue.Code == "decision.missing"
                && issue.Subject.Id == selection);
        }
        else
        {
            advancement.ClassChoices.Single().Answers.Should().Equal(answers);
        }

        // act
        var cleared = provider.Reconcile(before, rules.RecordChoice(before, selection, []),
            Context(CompositionEditKind.Choice, 7, selection));
        var inactive = provider.Reconcile(cleared, rules.SetSourceRestrictions(cleared, []),
            Context(CompositionEditKind.SourceRestriction, 8));
        var restored = provider.Reconcile(inactive, rules.SetSourceRestrictions(inactive, [_source]),
            Context(CompositionEditKind.SourceRestriction, 9));

        // assert
        var result = BuildRules.Facts(restored);
        result.Advancement!.ClassChoices.Single().Answers.Should().BeEmpty();
        result.Choices.Should().NotContainKey($"{_root}/class/{_fighter}/masteries");
        result.Choices.Should().NotContainKey(selection);
        result.Advancement.MigrationBaseline!.HasSameProvenance(baseline).Should().BeTrue();
        rules.View(restored).Selections.Single(item => item.Id == selection).Answers.Should().BeEmpty();
        AssertPersistedRoundTrip(restored);
    }

    [TestMethod]
    public void StaleResolutionIdentityAndProvenanceReplacement_AreRejectedWithoutMutatingOriginal()
    {
        // arrange
        var (rules, provider, before) = Fixture([]);
        var candidate = rules.AssignAbilities(before, new Dictionary<string, int> { ["constitution"] = 14 });
        var original = BuildRules.Facts(before).Advancement!;

        // act
        Action stale = () => provider.Reconcile(before, candidate, Context(CompositionEditKind.AbilityInput, 6));
        var changed = BuildRules.Facts(candidate);
        var baseline = original.MigrationBaseline!;
        var wrong = new FighterMigrationBaseline(baseline.EntryId, baseline.BaselineId, baseline.Method,
            baseline.RuleInput, baseline.HistoricalGainTimeModifier, baseline.HistoricalPlayerRawInput, baseline.Status,
            baseline.Approval with { OwnerId = Guid.NewGuid() }, baseline.PendingReasonsAtApproval);
        var substituted = FighterAdvancementFacts.CreateMigrated(original.Entries, original.ClassChoices, [], [], wrong);
        var forged = Compose(new(changed.Choices, changed.Inputs, changed.Receipts, changed.ArmorId, changed.WeaponId,
            changed.AbilityGeneration, changed.OptionOverrides, changed.SourceIds, substituted, changed.WieldIntents));
        Action replacement = () => provider.Reconcile(before, forged, Context(CompositionEditKind.AbilityInput, 7));

        // assert
        stale.Should().Throw<InvalidSavedBuildCompositionException>();
        replacement.Should().Throw<InvalidOperationException>();
        BuildRules.Facts(before).Inputs.Should().BeEmpty();
        BuildRules.Facts(before).Advancement!.MigrationBaseline.Should().BeSameAs(baseline);
    }

    [TestMethod]
    [DataRow("1.2.0", false)]
    [DataRow("1.3.0", true)]
    public void RuntimeRejectsWrongExactPinOrDigest(string version, bool altered)
    {
        // arrange
        var (_, _, before) = Fixture([]);
        var pack = LoadPack(version, altered);
        var content = new CharacterContentBinding(pack.PackId, version, _root);
        var provider = new CharacterAdvancementCapabilityProvider(new("DND5E5", pack.PackId, version, _root,
            "character-advancement", 1), pack.RawPackSha256, pack.Elements[_fighter].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, content);

        // act
        Action validate = () => provider.ValidateAdvancementBuild(before);
        Action build = () => rules.Validate(before);

        // assert
        validate.Should().Throw<InvalidSavedBuildCompositionException>();
        build.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void GenericEquipmentAndWieldCopies_PreserveAllMigrationMetadataAndMastery()
    {
        // arrange
        var (rules, provider, current) = Fixture(["srd521:mastery:javelin", "srd521:mastery:flail"]);
        var original = BuildRules.Facts(current).Advancement!;
        long revision = 7;
        void Edit(ICharacterComposition candidate, CompositionEditKind kind, string? selection = null)
        {
            current = provider.Reconcile(current, candidate, Context(kind, revision++, selection));
            CharacterAdvancementCapabilityProvider.SameAdvancementIntent(
                original, BuildRules.Facts(current).Advancement).Should().BeTrue();
        }

        // act
        Edit(rules.ChangeAbilityGeneration(current, "physical-dice", false), CompositionEditKind.AbilityGeneration);
        BuildRules.Facts(current).AbilityGeneration.Rolls.Should().BeEmpty();
        Edit(rules.AssignAbilities(current, new Dictionary<string, int>()), CompositionEditKind.AbilityInput);
        Edit(rules.RecordChoice(current, $"{_root}/species", ["srd521:species:human"]),
            CompositionEditKind.Choice, $"{_root}/species");
        var equipment = $"{_root}/class/{_fighter}/equipment";
        Edit(rules.RecordChoice(current, equipment, ["srd521:fighter-package:a"]), CompositionEditKind.Choice, equipment);
        Edit(rules.ClaimEquipment(current, equipment), CompositionEditKind.EquipmentClaim);
        var items = BuildRules.Facts(current).Receipts.Single().Items;
        var armor = items.Single(item => item.ElementId == "srd521:item:chain-mail").Id;
        var weapon = items.Single(item => item.ElementId == "srd521:item:greatsword").Id;
        Edit(rules.Equip(current, armor, null), CompositionEditKind.EquipmentAllocation);
        Edit(provider.Apply(current, new FighterWieldCommand(weapon, ["left", "right"])), CompositionEditKind.CapabilityEdit);
        Edit(provider.Apply(current, new FighterWieldCommand(null, null)), CompositionEditKind.CapabilityEdit);
        Edit(provider.Apply(current, new FighterClearWieldIntentCommand(weapon)), CompositionEditKind.CapabilityEdit);

        // assert
        BuildRules.Facts(current).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        BuildRules.Facts(current).WieldIntents.Should().BeEmpty();
        BuildRules.Facts(current).Receipts.Should().ContainSingle();
        // This exact pack declares no option offers; rejecting an unknown override must not erase facts.
        Action unsupported = () => rules.SetCharacterOptionOverride(current, "undeclared-offer", true);
        unsupported.Should().Throw<ArgumentException>();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(
            original, BuildRules.Facts(current).Advancement).Should().BeTrue();
        AssertPersistedRoundTrip(current);
    }

    [TestMethod]
    public void LevelCorrectionAndNumericCapabilityCopies_PreserveResolvedBaselineWithoutRebasing()
    {
        // arrange
        var (rules, provider, current) = Fixture([]);
        current = provider.Reconcile(current, rules.ChangeAbilityGeneration(current, "physical-dice", false),
            Context(CompositionEditKind.AbilityGeneration, 7));
        current = provider.Reconcile(current, rules.AssignAbilities(current,
            new Dictionary<string, int> { ["constitution"] = 14 }), Context(CompositionEditKind.AbilityInput, 8));
        var original = BuildRules.Facts(current).Advancement!.MigrationBaseline!;
        var entry = original.EntryId;

        // act
        var levelTwo = provider.Apply(current, new FighterLevelCommand(entry, 2,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]));
        current = provider.Reconcile(current, levelTwo, Context(CompositionEditKind.CapabilityEdit, 9));
        var gain = BuildRules.Facts(current).Advancement!.HitPointGains.Single();
        var correctionIdentity = EditAcceptanceCandidate.Create(Guid.NewGuid(), 10);
        var correction = provider.Apply(current, new FighterHitPointGainCorrectionCommand(correctionIdentity.OperationId,
            Guid.Parse(gain.GainId), FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 7));
        current = provider.Reconcile(current, correction, new(CompositionEditKind.CapabilityEdit, null, correctionIdentity));
        var levelFour = provider.Apply(current, new FighterGainEditCommand(entry, 4,
            [new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed, null),
                new(4, FighterAdvancementFacts.HitPointGainMethod.Fixed, null)]));
        current = provider.Reconcile(current, levelFour, Context(CompositionEditKind.CapabilityEdit, 11));
        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:general-feat:ability-score-improvement";
        current = provider.Reconcile(current, rules.RecordChoice(current, selection, [feat]),
            Context(CompositionEditKind.Choice, 12, selection));
        var numeric = provider.Apply(current, new FighterAbilityIncreaseCommand(selection, feat, "ability-increase",
            [new("srd521:ability:constitution", 2)]));
        current = provider.Reconcile(current, numeric, Context(CompositionEditKind.CapabilityEdit, 13));

        // assert
        var facts = BuildRules.Facts(current).Advancement!;
        facts.Version.Should().Be(5);
        facts.MigrationBaseline!.HasSameProvenance(original).Should().BeTrue();
        facts.AbilityIncreases.Should().ContainSingle();
        facts.HitPointGains.Should().HaveCount(3);
        facts.HitPointGains.Single(item => item.GainId == gain.GainId).LastCorrectionOperationId
            .Should().Be(correctionIdentity.OperationId);
        rules.View(current).Abilities.Single(item => item.Id == "constitution").Modifier.Should().Be(3);
        facts.MigrationBaseline.Resolution!.BaselineBase.Should().Be(12);
        FighterAdvancementLifecycle.ProjectMigrationBaseline(facts, 3).Contribution.Should().Be(13);
        AssertPersistedRoundTrip(current);
    }

    [TestMethod]
    public void LaterInputChangeAndAbsence_PreserveResolution_AndDoNotUseFallback()
    {
        // arrange
        var (rules, provider, current) = Fixture([]);
        current = provider.Reconcile(current, rules.ChangeAbilityGeneration(current, "physical-dice", false),
            Context(CompositionEditKind.AbilityGeneration, 7));
        current = provider.Reconcile(current, rules.AssignAbilities(current,
            new Dictionary<string, int> { ["constitution"] = 14 }), Context(CompositionEditKind.AbilityInput, 8));
        var original = BuildRules.Facts(current).Advancement!.MigrationBaseline!;

        // act
        var changed = provider.Reconcile(current, rules.AssignAbilities(current,
            new Dictionary<string, int> { ["constitution"] = 16 }), Context(CompositionEditKind.AbilityInput, 9));
        var absent = provider.Reconcile(changed, rules.AssignAbilities(changed, new Dictionary<string, int>()),
            Context(CompositionEditKind.AbilityInput, 10));

        // assert
        rules.View(changed).Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(13);
        rules.View(absent).Statistics.Single(item => item.Id == "hit-points").Value.Should().BeNull();
        BuildRules.Facts(absent).Advancement!.MigrationBaseline!.HasSameProvenance(original).Should().BeTrue();
        Action invalid = () => rules.AssignAbilities(absent, new Dictionary<string, int> { ["constitution"] = 19 });
        invalid.Should().Throw<ArgumentException>();
        BuildRules.Facts(absent).Inputs.Should().BeEmpty();
    }

    [TestMethod]
    public void NameNavigationAndDetails_DoNotCopyOrAlterMigrationFacts_AndCodecPreservesMetadata()
    {
        // arrange
        var (rules, provider, composition) = Fixture([]);
        var baseline = BuildRules.Facts(composition).Advancement!.MigrationBaseline!;
        var character = Character.Reconstitute(new CharacterId(baseline.Approval.CharacterId),
            baseline.Approval.OwnerId, "Migrated", new(new Ruleset(), rules.Content, composition));
        var candidate = EditAcceptanceCandidate.Create(Guid.NewGuid(), 7);

        // act
        character.EnsureNavigation("concept", candidate);
        character.SetLastStage("abilities", candidate);
        character.SetDetails(new(null, null, null, null), candidate);
        character.Rename("Retained", candidate);
        var facts = BuildRules.Facts(character.Build!.Composition);

        // assert
        facts.Should().BeSameAs(BuildRules.Facts(composition));
        character.IsPreparedFor(candidate).Should().BeTrue();
        var jsonFacts = JsonSerializer.SerializeToNode(new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts,
            facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds,
            null, facts.WieldIntents))!;
        jsonFacts["Advancement"] = JsonNode.Parse(FighterMigratedFactsJson.Write(facts.Advancement!, new()).GetRawText());
        var saved = JsonSerializer.Serialize(new { Build = new BuildPart("awaiting-choices"), Facts = jsonFacts });
        Action decode = () => new Ruleset().DeserializePersistedComposition(saved);
        Action validatePersisted = () => provider.ValidatePersistedComposition(composition);
        decode.Should().NotThrow();
        validatePersisted.Should().Throw<InvalidSavedBuildCompositionException>();
        AssertPersistedRoundTrip(composition);
    }

    [TestMethod]
    [DataRow("point-buy")]
    [DataRow("application-rolls")]
    public void GenerationAndReroll_UseActualRecordedInput_AndPreserveFirstResolution(string method)
    {
        // arrange
        var (rules, provider, before) = Fixture([]);
        var identity = EditAcceptanceCandidate.Create(Guid.NewGuid(), 7);

        // act
        var candidate = rules.ChangeAbilityGeneration(before, method, false);
        var input = BuildRules.Facts(candidate).Inputs["constitution"];
        var modifier = (int)Math.Floor((input - 10) / 2.0);
        var resolved = provider.Reconcile(before, candidate,
            new(CompositionEditKind.AbilityGeneration, null, identity));

        // assert
        BuildRules.Facts(candidate).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        var baseline = BuildRules.Facts(resolved).Advancement!.MigrationBaseline!;
        baseline.Resolution!.ConstitutionInput.Should().Be(input);
        baseline.Resolution.EffectiveConstitutionModifier.Should().Be(modifier);
        baseline.Resolution.BaselineBase.Should().Be(10 + modifier);
        baseline.Resolution.OperationId.Should().Be(identity.OperationId);
        baseline.HistoricalPlayerRawInput.State.Should().Be(FighterMigrationHistoricalPlayerInputState.NotRecorded);
        if (method == "application-rolls")
        {
            var rerolled = provider.Reconcile(resolved, rules.ChangeAbilityGeneration(resolved, method, true),
                Context(CompositionEditKind.AbilityGeneration, 8));
            BuildRules.Facts(rerolled).AbilityGeneration.Rolls.Should().HaveCount(6);
            BuildRules.Facts(rerolled).Advancement!.MigrationBaseline!.HasSameProvenance(baseline).Should().BeTrue();
        }
        AssertPersistedRoundTrip(resolved);
    }

    [TestMethod]
    public void RuntimeRejectsDuplicateMasteryAuthorityAndUnsupportedClassReference()
    {
        // arrange
        var (_, provider, before) = Fixture(["srd521:mastery:flail"]);
        var facts = BuildRules.Facts(before);
        var advancement = facts.Advancement!;
        var duplicate = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value);
        duplicate[advancement.MigrationBaseline!.Approval.TargetMasterySelectionId] = [];
        var doubleAuthority = Compose(new(duplicate, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement, facts.WieldIntents));
        var unsupported = advancement.With(classChoices:
            [advancement.ClassChoices.Single() with { DecisionId = "fabricated-decision" }]);
        var wrongReference = Compose(new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, unsupported, facts.WieldIntents));

        // act
        Action duplicateRead = () => provider.ValidateAdvancementBuild(doubleAuthority);
        Action unknownRead = () => provider.ValidateAdvancementBuild(wrongReference);

        // assert
        duplicateRead.Should().Throw<InvalidSavedBuildCompositionException>();
        unknownRead.Should().Throw<InvalidSavedBuildCompositionException>();
        advancement.ClassChoices.Single().Answers.Should().Equal("srd521:mastery:flail");
    }

    [TestMethod]
    public void AbsentNumericIntent_DoesNotInventGain_AndLaterNumericEditDoesNotRebaseKnownInput()
    {
        // arrange
        var (rules, provider, current) = Fixture([]);
        var entry = BuildRules.Facts(current).Advancement!.MigrationBaseline!.EntryId;
        var leveled = provider.Apply(current, new FighterLevelCommand(entry, 4,
            Enumerable.Range(2, 3).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()));
        current = provider.Reconcile(current, leveled, Context(CompositionEditKind.CapabilityEdit, 7));
        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:general-feat:ability-score-improvement";
        current = provider.Reconcile(current, rules.RecordChoice(current, selection, [feat]),
            Context(CompositionEditKind.Choice, 8, selection));
        var firstInput = EditAcceptanceCandidate.Create(Guid.NewGuid(), 9);
        current = provider.Reconcile(current, rules.AssignAbilities(current,
            new Dictionary<string, int> { ["constitution"] = 14 }), new(CompositionEditKind.AbilityInput, null, firstInput));
        var original = BuildRules.Facts(current).Advancement!.MigrationBaseline!;
        original.Resolution!.BaselineBase.Should().Be(12);
        original.Resolution.OperationId.Should().Be(firstInput.OperationId);
        original.Resolution.Revision.Should().Be(10);
        var identity = EditAcceptanceCandidate.Create(Guid.NewGuid(), 10);

        // act
        var numeric = provider.Apply(current, new FighterAbilityIncreaseCommand(selection, feat, "ability-increase",
            [new("srd521:ability:constitution", 2)]));
        var resolved = provider.Reconcile(current, numeric, new(CompositionEditKind.CapabilityEdit, null, identity));

        // assert
        var baseline = BuildRules.Facts(resolved).Advancement!.MigrationBaseline!;
        baseline.HasSameProvenance(original).Should().BeTrue();
        var constitution = rules.View(resolved).Abilities.Single(ability => ability.Id == "constitution");
        constitution.Score.Should().Be(16);
        constitution.Sources.Should().Contain(FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", feat));
        FighterAdvancementLifecycle.ProjectMigrationBaseline(BuildRules.Facts(resolved).Advancement!, 3)
            .Contribution.Should().Be(13);
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(false, 1)]
    [DataRow(false, 2)]
    [DataRow(true, 0)]
    [DataRow(true, 1)]
    [DataRow(true, 2)]
    public void DormantMasteryClear_UsesCharacterChoicePath_PreservesEmptyIdentity_AndNeverResurrects(
        bool removeSource, int state)
    {
        // arrange
        IReadOnlyList<string>? answers = state switch
        {
            0 => null, 1 => [], _ => ["srd521:mastery:javelin", "srd521:mastery:flail"]
        };
        var (rules, provider, before) = Fixture(answers);
        long revision = 7;
        if (state == 2)
        {
            before = provider.Reconcile(before, rules.AssignAbilities(before,
                new Dictionary<string, int> { ["constitution"] = 14 }), Context(CompositionEditKind.AbilityInput, revision++));
        }
        var original = BuildRules.Facts(before).Advancement!;
        var selection = original.MigrationBaseline!.Approval.TargetMasterySelectionId;
        var kind = removeSource ? CompositionEditKind.SourceRestriction : CompositionEditKind.Choice;
        var dormant = provider.Reconcile(before, removeSource ? rules.SetSourceRestrictions(before, [])
            : rules.RecordChoice(before, $"{_root}/class", []), Context(kind, revision++, removeSource ? null : $"{_root}/class"));
        var dormantFacts = BuildRules.Facts(dormant);
        var view = rules.View(dormant);
        view.Selections.Should().NotContain(item => item.Id == selection);
        view.RetainedAnswers.Where(item => item.DecisionId == selection).Should().HaveCount(answers?.Count ?? 0);
        dormantFacts.Advancement!.ClassChoices.Count.Should().Be(answers is null ? 0 : 1);
        if (answers is not null)
        {
            dormantFacts.Advancement.ClassChoices.Single().Answers.Should().Equal(answers);
        }
        var baseline = original.MigrationBaseline;
        var character = Character.Reconstitute(new CharacterId(baseline.Approval.CharacterId),
            baseline.Approval.OwnerId, "Dormant", new(new Ruleset(), rules.Content, dormant));
        var acceptance = EditAcceptanceCandidate.Create(Guid.NewGuid(), revision++);
        character.EnsureNavigation("concept", acceptance);

        // act
        character.RecordChoice(rules, selection, [], acceptance, provider);
        var cleared = character.Build!.Composition;
        var restored = provider.Reconcile(cleared, removeSource ? rules.SetSourceRestrictions(cleared, [_source])
            : rules.RecordChoice(cleared, $"{_root}/class", [_fighter]),
            Context(kind, revision, removeSource ? null : $"{_root}/class"));

        // assert
        character.IsPreparedFor(acceptance).Should().BeTrue();
        var clearedFacts = BuildRules.Facts(cleared);
        clearedFacts.Advancement!.Entries.Single().Active.Should().BeFalse();
        clearedFacts.Advancement.ClassChoices.Single().Answers.Should().BeEmpty();
        clearedFacts.Choices.Should().BeEquivalentTo(dormantFacts.Choices);
        clearedFacts.Inputs.Should().BeEquivalentTo(dormantFacts.Inputs);
        clearedFacts.SourceIds.Should().Equal(dormantFacts.SourceIds!);
        rules.View(cleared).RetainedAnswers.Should().NotContain(item => item.DecisionId == selection);
        var result = BuildRules.Facts(restored).Advancement!;
        result.Entries.Single().Should().Be(original.Entries.Single());
        result.ClassChoices.Single().Answers.Should().BeEmpty();
        result.MigrationBaseline!.HasSameProvenance(baseline).Should().BeTrue();
        result.HitPointGains.Should().BeEmpty();
        rules.View(restored).Selections.Single(item => item.Id == selection).Answers.Should().BeEmpty();
        var roundTrip = FighterMigratedFactsJson.Read(FighterMigratedFactsJson.Write(result, new()), new());
        roundTrip.ClassChoices.Single().Answers.Should().BeEmpty();
        roundTrip.MigrationBaseline!.HasSameProvenance(baseline).Should().BeTrue();
        AssertPersistedRoundTrip(restored);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DormantMastery_NonemptyReplacementIsRejectedWithoutMutatingCharacter(bool removeSource)
    {
        // arrange
        var (rules, provider, before) = Fixture(["srd521:mastery:javelin", "srd521:mastery:flail"]);
        var dormant = provider.Reconcile(before, removeSource ? rules.SetSourceRestrictions(before, [])
            : rules.RecordChoice(before, $"{_root}/class", []),
            Context(removeSource ? CompositionEditKind.SourceRestriction : CompositionEditKind.Choice, 7,
                removeSource ? null : $"{_root}/class"));
        var baseline = BuildRules.Facts(dormant).Advancement!.MigrationBaseline!;
        var character = Character.Reconstitute(new CharacterId(baseline.Approval.CharacterId),
            baseline.Approval.OwnerId, "Dormant", new(new Ruleset(), rules.Content, dormant));
        var build = character.Build;
        var acceptance = EditAcceptanceCandidate.Create(Guid.NewGuid(), 8);

        // act
        Action rejected = () => character.RecordChoice(rules, baseline.Approval.TargetMasterySelectionId,
            ["srd521:mastery:flail"], acceptance, provider);

        // assert
        rejected.Should().Throw<ArgumentException>();
        character.Build.Should().BeSameAs(build);
        character.IsPreparedFor(acceptance).Should().BeFalse();
        BuildRules.Facts(dormant).Advancement!.ClassChoices.Single().Answers.Should()
            .Equal("srd521:mastery:javelin", "srd521:mastery:flail");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void DormantClear_RejectsFabricatedOrNonMasteryIdentity(int variant)
    {
        // arrange
        var (rules, _, dormant) = Fixture(["srd521:mastery:flail"], inactive: true);
        var baseline = BuildRules.Facts(dormant).Advancement!.MigrationBaseline!;
        var selection = variant switch
        {
            0 => FighterChoiceIdentity.Selection(Guid.NewGuid(), [$"{_root}/class", _fighter], "masteries"),
            1 => FighterChoiceIdentity.Selection(baseline.EntryId, [_fighter, "class-level:4"], "masteries"),
            2 => FighterChoiceIdentity.Selection(baseline.EntryId, [$"{_root}/class", _fighter], "fabricated"),
            3 => baseline.Approval.SourceMasterySelectionId,
            _ => baseline.Approval.TargetMasterySelectionId + "!"
        };

        // act
        Action rejected = () => rules.RecordChoice(dormant, selection, []);

        // assert
        rejected.Should().Throw<ArgumentException>();
        BuildRules.Facts(dormant).Advancement!.ClassChoices.Single().Answers.Should().Equal("srd521:mastery:flail");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DormantClear_DifferentPreparedOperationOrRevision_IsNoMutation(bool differentRevision)
    {
        // arrange
        var (rules, provider, dormant) = Fixture(["srd521:mastery:flail"], inactive: true);
        var baseline = BuildRules.Facts(dormant).Advancement!.MigrationBaseline!;
        var character = Character.Reconstitute(new CharacterId(baseline.Approval.CharacterId),
            baseline.Approval.OwnerId, "Dormant", new(new Ruleset(), rules.Content, dormant));
        var prepared = EditAcceptanceCandidate.Create(Guid.NewGuid(), 7);
        character.EnsureNavigation("concept", prepared);
        var other = EditAcceptanceCandidate.Create(differentRevision ? prepared.OperationId : Guid.NewGuid(),
            differentRevision ? 8 : 7);
        var build = character.Build;

        // act
        Action rejected = () => character.RecordChoice(rules, baseline.Approval.TargetMasterySelectionId, [], other, provider);

        // assert
        rejected.Should().Throw<InvalidOperationException>();
        character.Build.Should().BeSameAs(build);
        character.IsPreparedFor(prepared).Should().BeTrue();
        BuildRules.Facts(dormant).Advancement!.ClassChoices.Single().Answers.Should().Equal("srd521:mastery:flail");
    }

    [TestMethod]
    public void DormantClear_RequiresReconciler_AndCannotMasqueradeAsAnotherChoice()
    {
        // arrange
        var (rules, provider, dormant) = Fixture(["srd521:mastery:flail"], inactive: true);
        var baseline = BuildRules.Facts(dormant).Advancement!.MigrationBaseline!;
        var character = Character.Reconstitute(new CharacterId(baseline.Approval.CharacterId),
            baseline.Approval.OwnerId, "Dormant", new(new Ruleset(), rules.Content, dormant));
        var acceptance = EditAcceptanceCandidate.Create(Guid.NewGuid(), 7);
        var build = character.Build;

        // act
        Action missing = () => character.RecordChoice(rules, baseline.Approval.TargetMasterySelectionId, [], acceptance);
        var candidate = rules.RecordChoice(dormant, baseline.Approval.TargetMasterySelectionId, []);
        Action wrongContext = () => provider.Reconcile(dormant, candidate,
            new(CompositionEditKind.Choice, $"{_root}/class", acceptance));

        // assert
        missing.Should().Throw<InvalidOperationException>();
        wrongContext.Should().Throw<InvalidOperationException>();
        character.Build.Should().BeSameAs(build);
        character.IsPreparedFor(acceptance).Should().BeFalse();
        BuildRules.Facts(dormant).Advancement!.ClassChoices.Single().Answers.Should().Equal("srd521:mastery:flail");
    }

    [TestMethod]
    public void DormantClear_ChangesOnlyMasteryArray_LeavingOtherClassIntentAndOrderingUntouched()
    {
        // arrange
        var (rules, provider, before) = Fixture(["srd521:mastery:flail"]);
        var original = BuildRules.Facts(before).Advancement!;
        var entry = original.MigrationBaseline!.EntryId;
        var mastery = original.MigrationBaseline.Approval.TargetMasterySelectionId;
        before = provider.Reconcile(before, provider.Apply(before, new FighterLevelCommand(entry, 4,
            Enumerable.Range(2, 3).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray())),
            Context(CompositionEditKind.CapabilityEdit, 7));
        var featSelection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        before = provider.Reconcile(before, rules.RecordChoice(before, featSelection, ["srd521:general-feat:ability-score-improvement"]),
            Context(CompositionEditKind.Choice, 8, featSelection));
        var dormant = provider.Reconcile(before, rules.SetSourceRestrictions(before, []),
            Context(CompositionEditKind.SourceRestriction, 9));
        var dormantFacts = BuildRules.Facts(dormant).Advancement!;

        // act
        var cleared = provider.Reconcile(dormant, rules.RecordChoice(dormant, mastery, []),
            Context(CompositionEditKind.Choice, 10, mastery));

        // assert
        var result = BuildRules.Facts(cleared).Advancement!;
        result.ClassChoices.Should().HaveCount(2);
        result.ClassChoices[0].Should().BeEquivalentTo(dormantFacts.ClassChoices[0] with { Answers = [] });
        result.ClassChoices[1].Should().BeEquivalentTo(dormantFacts.ClassChoices[1]);
        result.Entries.Should().Equal(dormantFacts.Entries);
        result.HitPointGains.Should().Equal(dormantFacts.HitPointGains);
        result.AbilityIncreases.Should().BeEquivalentTo(dormantFacts.AbilityIncreases);
        result.MigrationBaseline!.HasSameProvenance(dormantFacts.MigrationBaseline!).Should().BeTrue();
        dormantFacts.ClassChoices[0].Answers.Should().Equal("srd521:mastery:flail");
    }

    [TestMethod]
    public void DormantClear_WithActualInput_LeavesBaselinePending_UntilAcceptedRestore_AndAllowsExplicitReselection()
    {
        // arrange
        var (rules, provider, before) = Fixture(["srd521:mastery:javelin", "srd521:mastery:flail"], inactive: true);
        before = provider.Reconcile(before, rules.AssignAbilities(before, new Dictionary<string, int> { ["constitution"] = 14 }),
            Context(CompositionEditKind.AbilityInput, 7));
        var original = BuildRules.Facts(before).Advancement!.MigrationBaseline!;
        var selection = original.Approval.TargetMasterySelectionId;
        var clearAcceptance = EditAcceptanceCandidate.Create(Guid.NewGuid(), 8);
        var restoreAcceptance = EditAcceptanceCandidate.Create(Guid.NewGuid(), 9);

        // act
        var cleared = provider.Reconcile(before, rules.RecordChoice(before, selection, []),
            new(CompositionEditKind.Choice, selection, clearAcceptance));
        var restored = provider.Reconcile(cleared, rules.SetSourceRestrictions(cleared, [_source]),
            new(CompositionEditKind.SourceRestriction, null, restoreAcceptance));
        var reselected = provider.Reconcile(restored,
            rules.RecordChoice(restored, selection, ["srd521:mastery:flail", "srd521:mastery:javelin"]),
            Context(CompositionEditKind.Choice, 10, selection));

        // assert
        BuildRules.Facts(cleared).Advancement!.MigrationBaseline!.HasSameProvenance(original).Should().BeTrue();
        BuildRules.Facts(cleared).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        BuildRules.Facts(restored).Advancement!.ClassChoices.Single().Answers.Should().BeEmpty();
        var resolved = BuildRules.Facts(restored).Advancement!.MigrationBaseline!;
        resolved.Approval.Should().Be(original.Approval);
        resolved.BaselineId.Should().Be(original.BaselineId);
        resolved.Resolution!.OperationId.Should().Be(restoreAcceptance.OperationId);
        resolved.Resolution.Revision.Should().Be(restoreAcceptance.AcceptedRevision);
        resolved.Resolution.BaselineBase.Should().Be(12);
        BuildRules.Facts(reselected).Advancement!.MigrationBaseline!.HasSameProvenance(resolved).Should().BeTrue();
        BuildRules.Facts(reselected).Advancement!.ClassChoices.Single().Answers.Should()
            .Equal("srd521:mastery:flail", "srd521:mastery:javelin");
        AssertPersistedRoundTrip(reselected);
    }

    [TestMethod]
    [DataRow("1.2.0", false)]
    [DataRow("1.3.0", true)]
    public void DormantClear_RequiresExactTargetPinAndDigest(string version, bool altered)
    {
        // arrange
        var (_, _, dormant) = Fixture(["srd521:mastery:flail"], inactive: true);
        var pack = LoadPack(version, altered);
        var rules = new BuildRules(pack, new(pack.PackId, version, _root));
        var selection = BuildRules.Facts(dormant).Advancement!.MigrationBaseline!.Approval.TargetMasterySelectionId;

        // act
        Action rejected = () => rules.RecordChoice(dormant, selection, []);

        // assert
        rejected.Should().Throw<InvalidSavedBuildCompositionException>();
        BuildRules.Facts(dormant).Advancement!.ClassChoices.Single().Answers.Should().Equal("srd521:mastery:flail");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DormantClear_RejectsDuplicateGenericAuthority_InsteadOfErasingIt(bool rawIdentity)
    {
        // arrange
        var (rules, _, dormant) = Fixture(["srd521:mastery:flail"], inactive: true);
        var facts = BuildRules.Facts(dormant);
        var baseline = facts.Advancement!.MigrationBaseline!;
        var choices = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value);
        choices[rawIdentity ? baseline.Approval.SourceMasterySelectionId : baseline.Approval.TargetMasterySelectionId] = [];
        var duplicate = Compose(new(choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement, facts.WieldIntents));

        // act
        Action rejected = () => rules.RecordChoice(duplicate, baseline.Approval.TargetMasterySelectionId, []);

        // assert
        rejected.Should().Throw<InvalidSavedBuildCompositionException>();
        BuildRules.Facts(duplicate).Choices.Should().BeEquivalentTo(choices);
        BuildRules.Facts(duplicate).Advancement!.ClassChoices.Single().Answers.Should().Equal("srd521:mastery:flail");
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.1.0")]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public void NonMigratedMastery_DormantClearRemainsUnavailable_AndOfferedClearRetainsLegacyMeaning(string version)
    {
        // arrange
        var pack = LoadPack(version);
        var content = new CharacterContentBinding(pack.PackId, version, _root);
        var rules = new BuildRules(pack, content);
        var provider = new CharacterAdvancementCapabilityProvider(new("DND5E5", pack.PackId, version, _root,
            "character-advancement", 1), pack.RawPackSha256, pack.Elements[_fighter].Property<FighterAdvancementProperty>()!, pack);
        var initial = rules.Initialize(content);
        var before = provider.Reconcile(initial, rules.RecordChoice(initial, $"{_root}/class", [_fighter]),
            Context(CompositionEditKind.Choice, 0, $"{_root}/class"));
        var advancement = BuildRules.Facts(before).Advancement!;
        var selection = version == "1.0.0" ? $"{_root}/class/{_fighter}/masteries"
            : FighterChoiceIdentity.Selection(Guid.Parse(advancement.Entries.Single().EntryId), [$"{_root}/class", _fighter], "masteries");
        before = provider.Reconcile(before, rules.RecordChoice(before, selection, ["srd521:mastery:flail"]),
            Context(CompositionEditKind.Choice, 1, selection));
        var dormant = provider.Reconcile(before, rules.SetSourceRestrictions(before, []),
            Context(CompositionEditKind.SourceRestriction, 2));

        // act
        Action unavailable = () => rules.RecordChoice(dormant, selection, []);
        var cleared = provider.Reconcile(before, rules.RecordChoice(before, selection, []),
            Context(CompositionEditKind.Choice, 2, selection));

        // assert
        unavailable.Should().Throw<ArgumentException>();
        var facts = BuildRules.Facts(cleared);
        facts.Advancement!.MigrationBaseline.Should().BeNull();
        if (version == "1.0.0")
        {
            facts.Choices[selection].Should().BeEmpty();
        }
        else
        {
            facts.Advancement.ClassChoices.Should().BeEmpty();
        }
        JsonSerializer.Serialize(cleared, cleared.GetType()).Should().NotBeNullOrWhiteSpace();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ContentOnlyValidation_CannotAuthorizeCopiedProvenance_TrustedContextRemainsRequired(bool wrongOwner)
    {
        // arrange
        var (rules, provider, composition) = Fixture(["srd521:mastery:flail"]);
        var baseline = BuildRules.Facts(composition).Advancement!.MigrationBaseline!;
        var characterId = wrongOwner ? baseline.Approval.CharacterId : Guid.NewGuid();
        var ownerId = wrongOwner ? Guid.NewGuid() : baseline.Approval.OwnerId;

        // act
        // Encoding is not authorization: only the trusted matched-row context
        // can reject otherwise self-consistent provenance copied to another owner.
        provider.ValidateAdvancementBuild(composition);
        var character = Character.Reconstitute(new CharacterId(characterId), ownerId,
            "Unbound migration probe", new(new Ruleset(), rules.Content, composition));
        Action save = () => JsonSerializer.Serialize(character.Build!.Composition, character.Build.Composition.GetType());
        Action persistedValidation = () => provider.ValidatePersistedComposition(character.Build!.Composition);
        Action contextualValidation = () => provider.ValidatePersistedComposition(character.Build!.Composition,
            CharacterCompositionValidationContext.Persisted(characterId, ownerId, "DND5E5", rules.Content,
                7, FighterMigrationBaseline.TargetPackDigest));

        // assert
        character.Build!.Composition.Should().BeSameAs(composition);
        var sameCharacter = characterId == baseline.Approval.CharacterId;
        var sameOwner = character.OwnerId == baseline.Approval.OwnerId;
        (sameCharacter && sameOwner).Should().BeFalse();
        save.Should().NotThrow();
        persistedValidation.Should().Throw<InvalidSavedBuildCompositionException>();
        contextualValidation.Should().Throw<InvalidSavedBuildCompositionException>();
        AssertPersistedRoundTrip(composition);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TrustedContext_RejectsCopiedCharacterOrOwner(bool wrongOwner)
    {
        // arrange
        var (_, provider, composition) = Fixture([], inactive: true);
        var approval = BuildRules.Facts(composition).Advancement!.MigrationBaseline!.Approval;
        var context = CharacterCompositionValidationContext.Persisted(
            wrongOwner ? approval.CharacterId : Guid.NewGuid(), wrongOwner ? Guid.NewGuid() : approval.OwnerId,
            "DND5E5", approval.Target.Content, 7, FighterMigrationBaseline.TargetPackDigest);

        // act
        Action validate = () => provider.ValidatePersistedComposition(composition, context);

        // assert
        validate.Should().Throw<InvalidSavedBuildCompositionException>();
        AssertPersistedRoundTrip(composition);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void TrustedContext_RejectsWrongBindingDigestOrRevision(int variant)
    {
        // arrange
        var (_, provider, composition) = Fixture([], inactive: true);
        var approval = BuildRules.Facts(composition).Advancement!.MigrationBaseline!.Approval;
        var context = CharacterCompositionValidationContext.Persisted(approval.CharacterId, approval.OwnerId,
            variant == 0 ? "TEST" : "DND5E5",
            variant == 1 ? approval.Source.Content : approval.Target.Content,
            variant == 3 ? 6 : 7, variant == 2 ? new string('B', 64) : FighterMigrationBaseline.TargetPackDigest);

        // act
        Action validate = () => provider.ValidatePersistedComposition(composition, context);

        // assert
        if (variant == 3)
        {
            validate.Should().Throw<InvalidSavedBuildCompositionException>();
        }
        else
        {
            validate.Should().Throw<CompositionContentValidatorConfigurationException>();
        }
    }

    [TestMethod]
    public void TrustedContext_AcceptsInactivePending_AndBindsOnlyFinalReconciledResolution()
    {
        // arrange
        var (rules, provider, before) = Fixture([], inactive: true);
        var approval = BuildRules.Facts(before).Advancement!.MigrationBaseline!.Approval;
        var persisted = CharacterCompositionValidationContext.Persisted(approval.CharacterId, approval.OwnerId,
            "DND5E5", rules.Content, 7, FighterMigrationBaseline.TargetPackDigest);
        var operation = EditAcceptanceCandidate.Create(Guid.NewGuid(), 8);
        var withInput = provider.Reconcile(before, rules.AssignAbilities(before,
            new Dictionary<string, int> { ["constitution"] = 14 }), Context(CompositionEditKind.AbilityInput, 7));
        var transient = rules.SetSourceRestrictions(withInput, [_source]);
        var candidateContext = CharacterCompositionValidationContext.Tentative(approval.CharacterId, approval.OwnerId,
            "DND5E5", rules.Content, FighterMigrationBaseline.TargetPackDigest, operation, false);

        // act
        provider.ValidatePersistedComposition(before, persisted);
        Action premature = () => provider.ValidatePersistedComposition(transient, candidateContext);
        var resolved = provider.Reconcile(withInput, transient, new(CompositionEditKind.SourceRestriction, null, operation));
        provider.ValidatePersistedComposition(resolved, candidateContext);
        var oldRevision = CharacterCompositionValidationContext.Persisted(approval.CharacterId, approval.OwnerId,
            "DND5E5", rules.Content, 8, FighterMigrationBaseline.TargetPackDigest);
        Action future = () => provider.ValidatePersistedComposition(resolved, oldRevision);
        var wrongOperation = CharacterCompositionValidationContext.Tentative(approval.CharacterId, approval.OwnerId,
            "DND5E5", rules.Content, FighterMigrationBaseline.TargetPackDigest,
            EditAcceptanceCandidate.Create(Guid.NewGuid(), 8), false);
        Action mismatch = () => provider.ValidatePersistedComposition(resolved, wrongOperation);

        // assert
        premature.Should().Throw<InvalidSavedBuildCompositionException>();
        future.Should().Throw<InvalidSavedBuildCompositionException>();
        mismatch.Should().Throw<InvalidSavedBuildCompositionException>();
        BuildRules.Facts(before).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        BuildRules.Facts(resolved).Advancement!.MigrationBaseline!.Resolution!.OperationId.Should().Be(operation.OperationId);
        AssertPersistedRoundTrip(resolved);
    }

    [TestMethod]
    public void TrustedMigrationCandidate_RequiresOriginalApprovalIdentity_AndBindingPolicyIsVersionIndependent()
    {
        // arrange
        var (_, provider, before) = Fixture([], inactive: true);
        var approval = BuildRules.Facts(before).Advancement!.MigrationBaseline!.Approval;
        var operation = EditAcceptanceCandidate.Create(approval.OperationId, approval.ExpectedSourceRevision);
        var candidate = CharacterCompositionValidationContext.Tentative(approval.CharacterId, approval.OwnerId,
            "DND5E5", approval.Target.Content, FighterMigrationBaseline.TargetPackDigest, operation, true);
        var wrong = CharacterCompositionValidationContext.Tentative(approval.CharacterId, approval.OwnerId,
            "DND5E5", approval.Target.Content, FighterMigrationBaseline.TargetPackDigest,
            EditAcceptanceCandidate.Create(Guid.NewGuid(), approval.ExpectedSourceRevision), true);

        // act
        provider.ValidatePersistedComposition(before, candidate);
        Action mismatch = () => provider.ValidatePersistedComposition(before, wrong);

        // assert
        mismatch.Should().Throw<InvalidSavedBuildCompositionException>();
        new Ruleset().RequiredContextualValidatorFor(approval.Target.Content).Should().Be(provider.Key);
        new Ruleset().RequiredContextualValidatorFor(approval.Source.Content).Should().BeNull();
        AssertPersistedRoundTrip(before);
    }

    private static CompositionEditContext Context(CompositionEditKind kind, long revision, string? selection = null)
    {
        return new(kind, selection, EditAcceptanceCandidate.Create(Guid.NewGuid(), revision));
    }

    private static (BuildRules Rules, CharacterAdvancementCapabilityProvider Provider, ICharacterComposition Before)
        Fixture(IReadOnlyList<string>? mastery, bool inactive = false)
    {
        var pack = LoadPack("1.3.0");
        var content = new CharacterContentBinding(pack.PackId, pack.Version, _root);
        var provider = new CharacterAdvancementCapabilityProvider(new("DND5E5", pack.PackId, pack.Version, _root,
            "character-advancement", 1), FighterMigrationBaseline.TargetPackDigest,
            pack.Elements[_fighter].Property<FighterAdvancementProperty>()!, pack);
        var character = Guid.NewGuid();
        var (entry, baselineId) = FighterMigrationIdentity.ForCharacter(character);
        var approval = new FighterMigrationApproval(character, Guid.NewGuid(), Guid.NewGuid(), 6, 7,
            new("DND5E5", new("srd-5.2.1", "0.2.0", _root), FighterMigrationBaseline.SourcePackDigest),
            new("DND5E5", content, FighterMigrationBaseline.TargetPackDigest), new string('A', 64), 1, 1,
            new(FighterMigrationInputState.Absent, null),
            new(inactive ? FighterMigrationContextState.Invalid : FighterMigrationContextState.Active,
                inactive ? "candidate.source-excluded" : null),
            new(inactive ? FighterMigrationContextState.Dormant : FighterMigrationContextState.Offered,
                inactive ? "decision.unavailable" : null),
            inactive ? FighterMigrationSourceSetState.ExplicitEmpty : FighterMigrationSourceSetState.Defaulted,
            mastery is not null, $"{_root}/class/{_fighter}/masteries",
            FighterChoiceIdentity.Selection(entry, [$"{_root}/class", _fighter], "masteries"));
        var baseline = new FighterMigrationBaseline(entry, baselineId,
            FighterMigrationBaselineMethod.StartingMigrationBaseline,
            new(FighterMigrationRuleInputKind.RuleConstant, 10, FighterMigrationRuleInputOrigin.Ruleset),
            new(FighterMigrationHistoricalModifierState.Unknown), new(FighterMigrationHistoricalPlayerInputState.NotRecorded),
            FighterMigrationBaselineStatus.Pending, approval,
            inactive ? [FighterMigrationPendingReason.ConstitutionInputAbsent, FighterMigrationPendingReason.FighterContextUnavailable]
                : [FighterMigrationPendingReason.ConstitutionInputAbsent]);
        var choices = new Dictionary<string, IReadOnlyList<string>> { [$"{_root}/class"] = [_fighter] };
        if (mastery is not null)
        {
            choices[approval.SourceMasterySelectionId] = mastery;
        }
        var source = new BuildFacts(choices, new Dictionary<string, int>(), [], null, null,
            sourceIds: inactive ? [] : null);
        var facts = FighterMigrationFactMapper.MapKnownSourceFacts(source, baseline);
        return (new BuildRules(pack, content), provider, Compose(facts));
    }

    private static CharacterComposition Compose(BuildFacts facts)
    {
        return new(new("awaiting-choices"), facts);
    }

    private static ContentPack LoadPack(string version, bool altered = false)
    {
        var file = version == "1.0.0" ? "srd-5.2.1-f05.json" : $"srd-5.2.1-f05-{version}.json";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            $"Starlights.RuleSets.DND5E5.Content.{file}")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        if (altered)
        {
            bytes.WriteByte((byte)' ');
        }
        bytes.Position = 0;
        var interpreter = new ContentPackInterpreter();
        return interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(bytes));
    }

    private static void AssertPersistedRoundTrip(ICharacterComposition composition)
    {
        var json = JsonSerializer.Serialize(composition, composition.GetType());
        var reopened = new Ruleset().DeserializePersistedComposition(json);
        JsonSerializer.Serialize(reopened, reopened.GetType()).Should().Be(json);
        BuildRules.Facts(reopened).Advancement!.UpcastPersisted().Should()
            .BeSameAs(BuildRules.Facts(reopened).Advancement);
    }
}
