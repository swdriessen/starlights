using AwesomeAssertions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterMigrationBaselineTests
{
    private const string _root = "srd521:character:default";
    private const string _fighter = "srd521:class:fighter";
    private static readonly Guid _character = Guid.Parse("12345678-1234-5678-9abc-def012345678");
    private static readonly Guid _approvalOperation = Guid.Parse("1cda8fe3-d126-4a07-9c89-904b4847a339");
    private static readonly string _hash = new('A', 64);

    [TestMethod]
    public void PendingBaseline_KeepsAbsentInputAndStableIdentities()
    {
        var approval = Approval();
        var baseline = Baseline(approval, FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);

        baseline.Validate();

        baseline.Resolution.Should().BeNull();
        baseline.RuleInput.Should().Be(new FighterMigrationRuleInput(
            FighterMigrationRuleInputKind.RuleConstant, 10, FighterMigrationRuleInputOrigin.Ruleset));
        baseline.HistoricalGainTimeModifier.State.Should().Be(FighterMigrationHistoricalModifierState.Unknown);
        baseline.HistoricalPlayerRawInput.State.Should().Be(FighterMigrationHistoricalPlayerInputState.NotRecorded);
        baseline.Approval.ConstitutionAtApproval.State.Should().Be(FighterMigrationInputState.Absent);
    }

    [TestMethod]
    public void ResolvedBaseline_BindsFirstResolutionToAcceptedOperationAndRevision()
    {
        var approval = Approval();
        var operation = Guid.NewGuid();
        var resolution = Resolution(operation, 8);
        var baseline = Baseline(approval, FighterMigrationBaselineStatus.Resolved,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], resolution);

        baseline.Validate();

        baseline.Resolution.Should().Be(resolution);
        baseline.Approval.Should().Be(approval);
        Action wrongBase = () => Baseline(approval, FighterMigrationBaselineStatus.Resolved,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], Resolution(operation, 8, baselineBase: 10)).Validate();
        Action wrongRevision = () => Baseline(approval, FighterMigrationBaselineStatus.Resolved,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], Resolution(operation, 6)).Validate();
        Action reusedOperation = () => Baseline(approval, FighterMigrationBaselineStatus.Resolved,
            [FighterMigrationPendingReason.ConstitutionInputAbsent],
            Resolution(_approvalOperation, 8)).Validate();
        wrongBase.Should().Throw<InvalidSavedBuildCompositionException>();
        wrongRevision.Should().Throw<InvalidSavedBuildCompositionException>();
        reusedOperation.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void PendingResolution_UsesExactTentativeCandidateAndDoesNotMutateHistory()
    {
        var pending = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var operation = Guid.NewGuid();
        var candidate = EditAcceptanceCandidate.Create(operation, 7);
        var resolved = pending.Resolve(Resolution(operation, 8), candidate);

        pending.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        resolved.Status.Should().Be(FighterMigrationBaselineStatus.Resolved);
        resolved.Approval.Should().Be(pending.Approval);
        resolved.EntryId.Should().Be(pending.EntryId);
        resolved.BaselineId.Should().Be(pending.BaselineId);
        resolved.HistoricalGainTimeModifier.Should().Be(pending.HistoricalGainTimeModifier);
        resolved.Resolution!.OperationId.Should().Be(operation);
        resolved.Resolution.Revision.Should().Be(8);

        Action wrongOperation = () => pending.Resolve(Resolution(Guid.NewGuid(), 8), candidate);
        Action wrongRevision = () => pending.Resolve(Resolution(operation, 9), candidate);
        Action stale = () => pending.Resolve(Resolution(operation, 7), EditAcceptanceCandidate.Create(operation, 6));
        var anotherOperation = Guid.NewGuid();
        Action reResolve = () => resolved.Resolve(Resolution(anotherOperation, 9),
            EditAcceptanceCandidate.Create(anotherOperation, 8));
        wrongOperation.Should().Throw<InvalidSavedBuildCompositionException>();
        wrongRevision.Should().Throw<InvalidSavedBuildCompositionException>();
        stale.Should().Throw<InvalidSavedBuildCompositionException>();
        reResolve.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void ApprovalTimeResolution_RequiresKnownInputAndActiveContext()
    {
        var approval = Approval() with
        {
            ConstitutionAtApproval = new(FighterMigrationInputState.Present, 14)
        };
        var resolution = Resolution(_approvalOperation, 7);
        Baseline(approval, FighterMigrationBaselineStatus.Resolved, [], resolution).Validate();

        Action missingInput = () => Baseline(Approval(), FighterMigrationBaselineStatus.Resolved, [], resolution).Validate();
        Action inactive = () => Baseline(approval with
        {
            FighterContextAtApproval = new(FighterMigrationContextState.Invalid, "candidate.source-excluded")
        }, FighterMigrationBaselineStatus.Resolved, [FighterMigrationPendingReason.FighterContextUnavailable],
            resolution).Validate();
        missingInput.Should().Throw<InvalidSavedBuildCompositionException>();
        inactive.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void Baseline_RejectsWrongPinIdentityOrUnexplainedPendingState()
    {
        var approval = Approval();
        Action wrongPin = () => Baseline(approval with
        {
            Target = approval.Target with { RawPackSha256 = _hash }
        }, FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null).Validate();
        Action noReason = () => Baseline(approval, FighterMigrationBaselineStatus.Pending, [], null).Validate();
        Action wrongSelection = () => Baseline(approval with { TargetMasterySelectionId = "other" },
            FighterMigrationBaselineStatus.Pending, [FighterMigrationPendingReason.ConstitutionInputAbsent], null).Validate();
        Action omittedTag = () => Baseline(approval with { ConstitutionAtApproval = new(default, 14) },
            FighterMigrationBaselineStatus.Pending, [FighterMigrationPendingReason.ConstitutionInputAbsent], null).Validate();
        Action contradictoryReason = () => Baseline(approval with { ConstitutionAtApproval = new(FighterMigrationInputState.Present, 14) },
            FighterMigrationBaselineStatus.Pending, [FighterMigrationPendingReason.ConstitutionInputAbsent], null).Validate();
        Action excludedButActive = () => Baseline(approval with { SourceSetAtApproval = FighterMigrationSourceSetState.ExplicitEmpty },
            FighterMigrationBaselineStatus.Pending, [FighterMigrationPendingReason.ConstitutionInputAbsent], null).Validate();
        wrongPin.Should().Throw<InvalidSavedBuildCompositionException>();
        noReason.Should().Throw<InvalidSavedBuildCompositionException>();
        wrongSelection.Should().Throw<InvalidSavedBuildCompositionException>();
        omittedTag.Should().Throw<InvalidSavedBuildCompositionException>();
        contradictoryReason.Should().Throw<InvalidSavedBuildCompositionException>();
        excludedButActive.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void Resolution_CapturesImmutableSourcesAndChecksEffectiveScore()
    {
        var abilitySources = new List<string> { "ability:constitution" };
        var activeSources = new List<string> { "source:srd-5.2.1" };
        var resolution = new FighterMigrationResolution(_approvalOperation, 7, 14, 14, 2, 12, _hash,
            abilitySources, activeSources);
        abilitySources.Clear();
        activeSources.Clear();
        var approval = Approval() with { ConstitutionAtApproval = new(FighterMigrationInputState.Present, 14) };

        Baseline(approval, FighterMigrationBaselineStatus.Resolved, [], resolution).Validate();
        resolution.AbilitySources.Should().Equal("ability:constitution");
        resolution.ActiveSources.Should().Equal("source:srd-5.2.1");

        var inconsistent = new FighterMigrationResolution(_approvalOperation, 7, 14, 13, 2, 12, _hash,
            ["ability:constitution"], ["source:srd-5.2.1"]);
        Action action = () => Baseline(approval, FighterMigrationBaselineStatus.Resolved, [], inconsistent).Validate();
        action.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void Json_RoundTripsPendingAndResolvedWithoutFabricatingHistory()
    {
        var options = new JsonSerializerOptions();
        var pending = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var pendingJson = FighterMigrationBaselineJson.Write(pending, options);
        pendingJson.TryGetProperty("Resolution", out _).Should().BeFalse();
        pendingJson.GetProperty("HistoricalGainTimeModifier").GetProperty("State").GetString().Should().Be("unknown");
        pendingJson.GetProperty("HistoricalPlayerRawInput").GetProperty("State").GetString().Should().Be("not-recorded");
        var readPending = FighterMigrationBaselineJson.Read(pendingJson, options);
        readPending.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        readPending.Resolution.Should().BeNull();
        readPending.Approval.SourceSetAtApproval.Should().Be(FighterMigrationSourceSetState.Defaulted);

        var operation = Guid.NewGuid();
        var resolved = Baseline(Approval(), FighterMigrationBaselineStatus.Resolved,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], Resolution(operation, 8));
        var readResolved = FighterMigrationBaselineJson.Read(FighterMigrationBaselineJson.Write(resolved, options), options);
        readResolved.Resolution!.OperationId.Should().Be(operation);
        readResolved.Resolution.Revision.Should().Be(8);
        readResolved.Resolution.AbilitySources.Should().Equal("ability:constitution");
    }

    [TestMethod]
    public void Json_RejectsMissingTagsDuplicatesNumericEnumsAndExplicitNullResolution()
    {
        var options = new JsonSerializerOptions();
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var json = FighterMigrationBaselineJson.Write(baseline, options).GetRawText();
        var missing = JsonNode.Parse(json)!.AsObject();
        missing["HistoricalGainTimeModifier"]!.AsObject().Remove("State");
        var numeric = JsonNode.Parse(json)!.AsObject();
        numeric["Status"] = 1;
        var explicitNull = JsonNode.Parse(json)!.AsObject();
        explicitNull["Resolution"] = null;
        var duplicate = json.Replace("\"Status\":\"pending\"", "\"Status\":\"pending\",\"Status\":\"pending\"",
            StringComparison.Ordinal);
        duplicate.Should().NotBe(json);

        Action readMissing = () => Read(missing.ToJsonString());
        Action readNumeric = () => Read(numeric.ToJsonString());
        Action readNull = () => Read(explicitNull.ToJsonString());
        Action readDuplicate = () => Read(duplicate);
        readMissing.Should().Throw<JsonException>();
        readNumeric.Should().Throw<JsonException>();
        readNull.Should().Throw<JsonException>();
        readDuplicate.Should().Throw<JsonException>();

        void Read(string value)
        {
            using var document = JsonDocument.Parse(value);
            FighterMigrationBaselineJson.Read(document.RootElement, options);
        }
    }

    [TestMethod]
    public void MigratedFacts_PreserveBaselineAndExactEmptyMasteryInCopies()
    {
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 1, true);
        var mastery = new FighterAdvancementFacts.ClassChoice(entry.EntryId,
            [$"{_root}/class", _fighter], "masteries", []);
        var facts = FighterAdvancementFacts.CreateMigrated([entry], [mastery], [], [], baseline);

        var copy = facts.With(entries: [entry with { Active = false }]);
        copy.ValidateStructure();
        copy.MigrationBaseline.Should().BeSameAs(baseline);
        copy.ClassChoices.Should().ContainSingle().Which.Answers.Should().BeEmpty();
        var operation = Guid.NewGuid();
        var resolved = facts.ResolveMigrationBaseline(Resolution(operation, 8),
            EditAcceptanceCandidate.Create(operation, 7));
        resolved.MigrationBaseline!.Resolution!.OperationId.Should().Be(operation);
        facts.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        resolved.ClassChoices.Should().ContainSingle().Which.Answers.Should().BeEmpty();
        var projection = FighterAdvancementLifecycle.ProjectMigrationBaseline(resolved, 3);
        projection.Adjustment.Should().Be(1);
        projection.Contribution.Should().Be(13);
        FighterAdvancementLifecycle.ProjectMigrationBaseline(resolved, null).Contribution.Should().BeNull();
        FighterAdvancementLifecycle.ProjectMigrationBaseline(facts, null).Contribution.Should().BeNull();
        Action overdue = () => FighterAdvancementLifecycle.ProjectMigrationBaseline(facts, 2);
        overdue.Should().Throw<InvalidSavedBuildCompositionException>();
        FighterAdvancementLifecycle.ProjectMigrationBaseline(
            resolved.With(entries: [entry with { Active = false }]), 3).Contribution.Should().BeNull();
        Action inactiveResolution = () => copy.ResolveMigrationBaseline(Resolution(operation, 8),
            EditAcceptanceCandidate.Create(operation, 7));
        inactiveResolution.Should().Throw<InvalidSavedBuildCompositionException>();
        Action upcast = () => copy.UpcastPersisted();
        upcast.Should().Throw<InvalidSavedBuildCompositionException>();
        Action serialize = () => JsonSerializer.Serialize(copy);
        serialize.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void MigratedFacts_RejectOtherEmptyChoicesAndFabricatedStartingGain()
    {
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 1, true);
        var choice = new FighterAdvancementFacts.ClassChoice(entry.EntryId,
            [$"{_root}/class", _fighter], "skills", []);
        var starting = new FighterAdvancementFacts.HitPointGain(Guid.NewGuid().ToString("D"),
            entry.EntryId, 1, FighterAdvancementFacts.HitPointGainRole.PrimaryStarting,
            FighterAdvancementFacts.HitPointGainMethod.Starting, 10,
            FighterAdvancementFacts.HitPointGainState.Pending, null, null);

        Action wrongChoice = () => FighterAdvancementFacts.CreateMigrated([entry], [choice], [], [], baseline);
        Action fabricatedGain = () => FighterAdvancementFacts.CreateMigrated([entry], [], [starting], [], baseline);
        wrongChoice.Should().Throw<InvalidSavedBuildCompositionException>();
        fabricatedGain.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void FactMapping_PreservesAbsentAndOrderedMasteryWithOneTargetAuthority()
    {
        var sourceKey = $"{_root}/class/{_fighter}/masteries";
        foreach (var answers in new IReadOnlyList<string>?[]
            { null, [], ["srd521:mastery:flail", "srd521:mastery:greatsword"] })
        {
            var choices = new Dictionary<string, IReadOnlyList<string>>
            {
                [$"{_root}/class"] = [_fighter],
                [$"{_root}/languages"] = ["srd521:language:elvish"]
            };
            if (answers is not null)
            {
                choices[sourceKey] = answers;
            }

            var receipt = new EquipmentReceipt($"{_root}/class/{_fighter}/equipment",
                "srd521:fighter-package:c", 155, []);
            var source = new BuildFacts(choices, new Dictionary<string, int>(), [receipt], null, null);
            var approval = Approval() with { MasteryPresentAtApproval = answers is not null };
            var baseline = Baseline(approval, FighterMigrationBaselineStatus.Pending,
                [FighterMigrationPendingReason.ConstitutionInputAbsent], null);

            var mapped = FighterMigrationFactMapper.MapKnownSourceFacts(source, baseline);

            mapped.Choices.Should().NotContainKey(sourceKey);
            mapped.Choices[$"{_root}/languages"].Should().Equal("srd521:language:elvish");
            mapped.Receipts.Should().ContainSingle().Which.Should().Be(receipt);
            mapped.SourceIds.Should().Equal("source:srd-5.2.1");
            mapped.WieldIntents.Should().BeEmpty();
            if (answers is null)
            {
                mapped.Advancement!.ClassChoices.Should().BeEmpty();
            }
            else
            {
                mapped.Advancement!.ClassChoices.Should().ContainSingle().Which.Answers.Should().Equal(answers);
            }
        }
    }

    [TestMethod]
    public void FactMapping_PreservesExplicitEmptySourcesAndRejectsMismatchedProvenance()
    {
        var sourceKey = $"{_root}/class/{_fighter}/masteries";
        var source = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>
        {
            [$"{_root}/class"] = [_fighter],
            [sourceKey] = []
        }, new Dictionary<string, int>(), [], null, null, sourceIds: []);
        var approval = Approval() with
        {
            SourceSetAtApproval = FighterMigrationSourceSetState.ExplicitEmpty,
            FighterContextAtApproval = new(FighterMigrationContextState.Invalid, "candidate.source-excluded"),
            MasteryContextAtApproval = new(FighterMigrationContextState.Dormant, "decision.unavailable")
        };
        var baseline = Baseline(approval, FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent, FighterMigrationPendingReason.FighterContextUnavailable],
            null);
        var mapped = FighterMigrationFactMapper.MapKnownSourceFacts(source, baseline);

        mapped.SourceIds.Should().BeEmpty();
        mapped.Advancement!.Entries.Should().ContainSingle().Which.Active.Should().BeFalse();
        mapped.Advancement.ClassChoices.Should().ContainSingle().Which.Answers.Should().BeEmpty();
        Action wrongProvenance = () => FighterMigrationFactMapper.MapKnownSourceFacts(source,
            Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
                [FighterMigrationPendingReason.ConstitutionInputAbsent], null));
        wrongProvenance.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void CandidateReferences_RequireExactTargetAndDeclaredMastery()
    {
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 1, true);
        var empty = new FighterAdvancementFacts.ClassChoice(entry.EntryId,
            [$"{_root}/class", _fighter], "masteries", []);
        var candidate = FighterAdvancementFacts.CreateMigrated([entry], [empty], [], [], baseline);

        Validator("1.3.0").ValidateMigratedReferences(candidate);
        Action wrongTarget = () => Validator("1.2.0").ValidateMigratedReferences(candidate);
        Action wrongDigest = () => Validator("1.3.0", alterBytes: true).ValidateMigratedReferences(candidate);
        Action unsupportedAnswer = () => Validator("1.3.0").ValidateMigratedReferences(
            candidate.With(classChoices: [empty with { Answers = ["srd521:mastery:not-declared"] }]));
        Action normalPersistedPath = () => Validator("1.3.0").Validate(candidate);
        wrongTarget.Should().Throw<InvalidSavedBuildCompositionException>();
        wrongDigest.Should().Throw<InvalidSavedBuildCompositionException>();
        unsupportedAnswer.Should().Throw<InvalidSavedBuildCompositionException>();
        normalPersistedPath.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void ClassifiedCurrentSource_MapsToTargetVerifiedReferencesWithoutWriting()
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        var document = reader.Read(stream);
        var binding = new CharacterContentBinding("srd-5.2.1", "0.2.0", _root);
        var rules = new BuildRules(interpreter.Interpret(document), binding);
        var source = rules.ChangeAbilityGeneration(rules.Initialize(binding), "physical-dice", false);
        source = rules.RecordChoice(source, $"{_root}/class", [_fighter]);
        source = rules.RecordChoice(source, $"{_root}/class/{_fighter}/masteries",
            ["srd521:mastery:javelin", "srd521:mastery:flail"]);
        var json = JsonSerializer.Serialize(source, source.GetType());
        var owner = Guid.NewGuid();

        var classified = FighterSourceClassifier.Classify(owner, _character,
            new SourceClassAuthority(owner, _character, SourceClassOrigin.CompositionOnly),
            binding, document, json, FighterSourceClassifier.PolicyVersion, "DND5E5");

        classified.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        var approval = Approval() with
        {
            OwnerId = owner,
            SourceSetAtApproval = FighterMigrationSourceSetState.ExplicitSingleton
        };
        var baseline = Baseline(approval, FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var mapped = FighterMigrationFactMapper.MapKnownSourceFacts(classified.Facts!, baseline);
        Validator("1.3.0").ValidateMigratedReferences(mapped.Advancement!);
        mapped.Advancement!.ClassChoices.Should().ContainSingle().Which.Answers
            .Should().Equal("srd521:mastery:javelin", "srd521:mastery:flail");
        JsonSerializer.Serialize(source, source.GetType()).Should().Be(json);
    }

    [TestMethod]
    public void MigratedHitPointProjection_IncludesBaselineWithoutInventingStartingGain()
    {
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 1, true);
        var pending = FighterAdvancementFacts.CreateMigrated([entry], [], [], [], baseline);
        var operation = Guid.NewGuid();
        var resolved = pending.ResolveMigrationBaseline(Resolution(operation, 8),
            EditAcceptanceCandidate.Create(operation, 7));
        var pack = LoadTargetPack("1.3.0");
        var lifecycle = new FighterAdvancementLifecycle(pack,
            pack.Elements[_fighter].Property<FighterAdvancementProperty>()!);

        var pendingProjection = lifecycle.ProjectHitPoints(pending, null);
        pendingProjection.MaximumHitPoints.Should().BeNull();
        var projection = lifecycle.ProjectHitPoints(resolved, 3);
        projection.MaximumHitPoints.Should().Be(13);
        projection.Gains.Should().BeEmpty();
        projection.MigrationBaseline!.Value.Adjustment.Should().Be(1);
        var gain = new FighterAdvancementFacts.HitPointGain(Guid.NewGuid().ToString("D"),
            entry.EntryId, 2, FighterAdvancementFacts.HitPointGainRole.ClassLevelGain,
            FighterAdvancementFacts.HitPointGainMethod.Fixed, 6,
            FighterAdvancementFacts.HitPointGainState.Accepted, 2, 8);
        var levelTwo = resolved.With(entries: [entry with { ClassLevel = 2 }], hitPointGains: [gain]);
        var levelTwoProjection = lifecycle.ProjectHitPoints(levelTwo, 3);
        levelTwoProjection.MaximumHitPoints.Should().Be(22);
        levelTwoProjection.Gains.Should().ContainSingle().Which.CurrentContribution.Should().Be(9);
        lifecycle.ProjectHitPoints(resolved, null).MaximumHitPoints.Should().BeNull();
        lifecycle.ProjectHitPoints(resolved.With(entries: [entry with { Active = false }]), 3)
            .MaximumHitPoints.Should().BeNull();
        Action overdue = () => lifecycle.ProjectHitPoints(pending, 2);
        var wrongPack = LoadTargetPack("1.3.0", alterBytes: true);
        var wrongLifecycle = new FighterAdvancementLifecycle(wrongPack,
            wrongPack.Elements[_fighter].Property<FighterAdvancementProperty>()!);
        Action wrongDigest = () => wrongLifecycle.ProjectHitPoints(resolved, 3);
        overdue.Should().Throw<InvalidSavedBuildCompositionException>();
        wrongDigest.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void AdvancementIntentComparison_PreservesMigrationProvenanceAcrossCopies()
    {
        var approval = Approval();
        var operation = Guid.NewGuid();
        var reasons = new[] { FighterMigrationPendingReason.ConstitutionInputAbsent };
        var baseline = Baseline(approval, FighterMigrationBaselineStatus.Resolved, reasons,
            Resolution(operation, 8));
        var options = new JsonSerializerOptions();
        var equivalent = FighterMigrationBaselineJson.Read(FighterMigrationBaselineJson.Write(baseline, options), options);
        var changedApproval = Baseline(approval with { OwnerId = Guid.NewGuid() },
            FighterMigrationBaselineStatus.Resolved, reasons, Resolution(operation, 8));
        var changedResolution = Baseline(approval, FighterMigrationBaselineStatus.Resolved, reasons,
            Resolution(Guid.NewGuid(), 8));
        var changedSources = Baseline(approval, FighterMigrationBaselineStatus.Resolved, reasons,
            new(operation, 8, 14, 14, 2, 12, _hash, ["ability:other"], ["source:srd-5.2.1"]));
        var pending = Baseline(approval, FighterMigrationBaselineStatus.Pending, reasons, null);
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 1, true);
        FighterAdvancementFacts Facts(FighterMigrationBaseline value)
        {
            return FighterAdvancementFacts.CreateMigrated([entry], [], [], [], value);
        }

        var original = Facts(baseline);
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, Facts(equivalent)).Should().BeTrue();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, Facts(changedApproval)).Should().BeFalse();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, Facts(changedResolution)).Should().BeFalse();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, Facts(changedSources)).Should().BeFalse();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, Facts(pending)).Should().BeFalse();
    }

    [TestMethod]
    public void MigratedLevelAndCorrectionCandidates_PreservePendingBaselineAndRemainUnserializable()
    {
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 1, true);
        var facts = FighterAdvancementFacts.CreateMigrated([entry], [], [], [], baseline);
        var pack = LoadTargetPack("1.3.0");
        var lifecycle = new FighterAdvancementLifecycle(pack,
            pack.Elements[_fighter].Property<FighterAdvancementProperty>()!);

        var leveled = lifecycle.SetFighterLevelWithGainIntents(facts, entry.EntryId, 2,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed, null)], 2);
        var gain = leveled.HitPointGains.Single();
        var corrected = lifecycle.CorrectHitPointGain(leveled, Guid.Parse(gain.GainId), Guid.NewGuid(),
            FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 7);

        leveled.MigrationBaseline.Should().BeSameAs(baseline);
        corrected.MigrationBaseline.Should().BeSameAs(baseline);
        corrected.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        corrected.HitPointGains.Single().RawInput.Should().Be(7);
        Action serialize = () => JsonSerializer.Serialize(corrected);
        serialize.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void MigratedFactsCodec_PreservesEmptyMasteryAndRejectsMalformedFacts()
    {
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Pending,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], null);
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 1, true);
        var mastery = new FighterAdvancementFacts.ClassChoice(entry.EntryId,
            [$"{_root}/class", _fighter], "masteries", []);
        var facts = FighterAdvancementFacts.CreateMigrated([entry], [mastery], [], [], baseline);
        var options = new JsonSerializerOptions();
        var json = FighterMigratedFactsJson.Write(facts, options);

        var restored = FighterMigratedFactsJson.Read(json, options);
        restored.ClassChoices.Should().ContainSingle().Which.Answers.Should().BeEmpty();
        restored.MigrationBaseline!.HasSameProvenance(baseline).Should().BeTrue();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(facts, restored).Should().BeTrue();

        var missing = JsonNode.Parse(json.GetRawText())!.AsObject();
        missing.Remove("MigrationBaseline");
        var unknown = JsonNode.Parse(json.GetRawText())!.AsObject();
        unknown["unexpected"] = true;
        var wrongVersion = JsonNode.Parse(json.GetRawText())!.AsObject();
        wrongVersion["Version"] = 4;
        var nullChoices = JsonNode.Parse(json.GetRawText())!.AsObject();
        nullChoices["ClassChoices"] = null;
        var invalidBaseline = JsonNode.Parse(json.GetRawText())!.AsObject();
        invalidBaseline["MigrationBaseline"]!["extra"] = true;
        var duplicate = json.GetRawText().Replace("\"Version\":5", "\"Version\":5,\"Version\":5",
            StringComparison.Ordinal);
        Action readMissing = () => Read(missing.ToJsonString());
        Action readUnknown = () => Read(unknown.ToJsonString());
        Action readWrongVersion = () => Read(wrongVersion.ToJsonString());
        Action readDuplicate = () => Read(duplicate);
        Action readNullChoices = () => Read(nullChoices.ToJsonString());
        Action readInvalidBaseline = () => Read(invalidBaseline.ToJsonString());
        readMissing.Should().Throw<JsonException>();
        readUnknown.Should().Throw<JsonException>();
        readWrongVersion.Should().Throw<JsonException>();
        readDuplicate.Should().Throw<JsonException>();
        readNullChoices.Should().Throw<InvalidSavedBuildCompositionException>();
        readInvalidBaseline.Should().Throw<JsonException>();

        void Read(string text)
        {
            using var document = JsonDocument.Parse(text);
            FighterMigratedFactsJson.Read(document.RootElement, options);
        }
    }

    [TestMethod]
    public void MigratedFactsCodec_PreservesResolvedHistoryAndOrderedAnswers()
    {
        var operation = Guid.NewGuid();
        var baseline = Baseline(Approval(), FighterMigrationBaselineStatus.Resolved,
            [FighterMigrationPendingReason.ConstitutionInputAbsent], Resolution(operation, 8));
        var entry = new FighterAdvancementFacts.ClassEntry(baseline.EntryId.ToString("D"),
            _fighter, $"{_root}/class", 0, 2, true);
        var mastery = new FighterAdvancementFacts.ClassChoice(entry.EntryId,
            [$"{_root}/class", _fighter], "masteries", ["srd521:mastery:flail", "srd521:mastery:javelin"]);
        var correction = Guid.NewGuid();
        var gain = new FighterAdvancementFacts.HitPointGain(Guid.NewGuid().ToString("D"), entry.EntryId, 2,
            FighterAdvancementFacts.HitPointGainRole.ClassLevelGain,
            FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll, 7,
            FighterAdvancementFacts.HitPointGainState.Accepted, 2, 9)
        {
            LastCorrectionOperationId = correction
        };
        var facts = FighterAdvancementFacts.CreateMigrated([entry], [mastery], [gain], [], baseline);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var saved = FighterMigratedFactsJson.Write(facts, options);
        var restored = FighterMigratedFactsJson.Read(saved, options);

        restored.ClassChoices.Single().Answers.Should().Equal(mastery.Answers);
        restored.HitPointGains.Single().Should().Be(gain);
        restored.MigrationBaseline!.HasSameProvenance(baseline).Should().BeTrue();
        restored.MigrationBaseline.Resolution!.OperationId.Should().Be(operation);
    }

    private static FighterAdvancementReferenceValidator Validator(string version, bool alterBytes = false)
    {
        var pack = LoadTargetPack(version, alterBytes);
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version,
            _root, "character-advancement", 1);
        return new FighterAdvancementReferenceValidator(key, pack.RawPackSha256, pack,
            pack.Elements[_fighter].Property<FighterAdvancementProperty>()!);
    }

    private static ContentPack LoadTargetPack(string version, bool alterBytes = false)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            $"Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-{version}.json")!;
        using var content = new MemoryStream();
        stream.CopyTo(content);
        if (alterBytes)
        {
            content.WriteByte((byte)' ');
        }
        content.Position = 0;
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        return interpreter.Interpret(reader.Read(content));
    }

    private static FighterMigrationApproval Approval()
    {
        var (entry, _) = FighterMigrationIdentity.ForCharacter(_character);
        return new(_character, Guid.NewGuid(), _approvalOperation, 6, 7,
            new("DND5E5", new CharacterContentBinding("srd-5.2.1", "0.2.0", _root),
                FighterMigrationBaseline.SourcePackDigest),
            new("DND5E5", new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", _root),
                FighterMigrationBaseline.TargetPackDigest),
            _hash, 1, 1, new(FighterMigrationInputState.Absent, null),
            new(FighterMigrationContextState.Active, null),
            new(FighterMigrationContextState.Offered, null), FighterMigrationSourceSetState.Defaulted, true,
            $"{_root}/class/{_fighter}/masteries",
            FighterChoiceIdentity.Selection(entry, [$"{_root}/class", _fighter], "masteries"));
    }

    private static FighterMigrationBaseline Baseline(
        FighterMigrationApproval approval,
        FighterMigrationBaselineStatus status,
        IReadOnlyList<FighterMigrationPendingReason> reasons,
        FighterMigrationResolution? resolution)
    {
        var (entry, baseline) = FighterMigrationIdentity.ForCharacter(approval.CharacterId);
        return new(entry, baseline, FighterMigrationBaselineMethod.StartingMigrationBaseline,
            new(FighterMigrationRuleInputKind.RuleConstant, 10, FighterMigrationRuleInputOrigin.Ruleset),
            new(FighterMigrationHistoricalModifierState.Unknown),
            new(FighterMigrationHistoricalPlayerInputState.NotRecorded), status, approval, reasons, resolution);
    }

    private static FighterMigrationResolution Resolution(Guid operationId, long revision, int baselineBase = 12)
    {
        return new(operationId, revision, 14, 14, 2, baselineBase, _hash,
            ["ability:constitution"], ["source:srd-5.2.1"]);
    }
}
