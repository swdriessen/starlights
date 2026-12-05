using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.ContentMigration;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.DND5E5.Building;

namespace Modules.Characters.Integration.Tests.ContentMigration;

/// <summary>Actual DND strict decoding, owner-bound reconstitution and atomic v5 edit persistence.</summary>
[TestClass]
public sealed class PersistedFighterV5Tests(TestContext testContext)
{
    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(0, 1)]
    [DataRow(0, 2)]
    [DataRow(1, 0)]
    [DataRow(1, 1)]
    [DataRow(1, 2)]
    [DataRow(2, 0)]
    [DataRow(2, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 0)]
    [DataRow(3, 1)]
    [DataRow(3, 2)]
    public async Task GenuineDecoderAndBothStores_RoundTripPendingResolvedInactiveAndMastery(int state, int mastery)
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken,
            inactive: state == 1, masteryState: mastery);
        if (state >= 2)
        {
            var character = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
            var operation = Operation(7);
            character.AssignAbilityScores(fixture.Rules, new Dictionary<string, int> { ["constitution"] = 14 },
                Stamp(operation), fixture.Provider);
            (await fixture.Edits.AcceptAsync(character, operation, testContext.CancellationToken)).Should().BeTrue();
            if (state == 3)
            {
                character = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
                operation = Operation(8);
                character.SetSourceRestrictions(fixture.Rules, [], Stamp(operation), fixture.Provider);
                (await fixture.Edits.AcceptAsync(character, operation, testContext.CancellationToken)).Should().BeTrue();
            }
        }
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);

        var json = await fixture.JsonAsync(testContext.CancellationToken);
        var decoded = fixture.Ruleset.DeserializePersistedComposition(json);
        var build = await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var edit = await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var unknownOwner = Guid.NewGuid();
        (await fixture.Builds.GetAsync(fixture.CharacterId, unknownOwner, testContext.CancellationToken)).Should().BeNull();
        (await fixture.Edits.ReadAsync(fixture.CharacterId, unknownOwner, testContext.CancellationToken)).Should().BeNull();

        JsonSerializer.Serialize(decoded, decoded.GetType()).Should().Be(json);
        JsonSerializer.Serialize(build!.Build!.Composition, build.Build.Composition.GetType()).Should().Be(json);
        JsonSerializer.Serialize(edit!.Character.Build!.Composition, edit.Character.Build.Composition.GetType()).Should().Be(json);
        var facts = ((CharacterComposition)decoded).Facts!.Advancement!;
        facts.Version.Should().Be(5);
        facts.Entries.Single().Active.Should().Be(state is 0 or 2);
        facts.ClassChoices.Count.Should().Be(mastery == 0 ? 0 : 1);
        if (mastery > 0)
        {
            facts.ClassChoices.Single().Answers.Should().Equal(mastery == 1 ? [] : ["srd521:mastery:javelin", "srd521:mastery:flail"]);
        }
        var baseline = PersistedFighterV5Fixture.Baseline(decoded);
        baseline["Status"]!.GetValue<string>().Should().Be(state >= 2 ? "resolved" : "pending");
        baseline["BaselineId"]!.GetValue<string>().Should().Be(PersistedFighterV5Fixture.BaselineId.ToString("D"));
        baseline["Approval"]!["CharacterId"]!.GetValue<string>().Should().Be(fixture.CharacterId.ToString("D"));
        fixture.Provider.ValidatedRawPackSha256.Should().Be(PersistedFighterV5Fixture.TargetDigest);
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow("copied-character")]
    [DataRow("owner")]
    [DataRow("entry")]
    [DataRow("baseline")]
    [DataRow("digest")]
    [DataRow("target-pin")]
    [DataRow("row-pin")]
    [DataRow("revision")]
    [DataRow("future-approval")]
    [DataRow("eligible-pending")]
    [DataRow("fabricated-answer")]
    [DataRow("duplicate-authority")]
    [DataRow("unknown-root-field")]
    [DataRow("unknown-facts-field")]
    [DataRow("unknown-baseline-field")]
    [DataRow("missing-field")]
    [DataRow("null-resolution")]
    [DataRow("duplicate-version")]
    [DataRow("duplicate-root")]
    [DataRow("malformed")]
    public async Task RealPersistedV5_InvalidOrCopiedPayloadFailsThroughBothStoresWithoutWrites(string fault)
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken,
            copiedCharacter: fault == "copied-character");
        var json = await fixture.JsonAsync(testContext.CancellationToken);
        var root = JsonNode.Parse(json)!;
        var facts = root["Facts"]!;
        var advancement = facts["Advancement"]!;
        var baseline = advancement["MigrationBaseline"]!;
        var approval = baseline["Approval"]!;
        switch (fault)
        {
            case "owner": approval["OwnerId"] = Guid.NewGuid(); break;
            case "entry": advancement["Entries"]![0]!["EntryId"] = Guid.NewGuid(); break;
            case "baseline": baseline["BaselineId"] = Guid.NewGuid(); break;
            case "digest": approval["Target"]!["RawPackSha256"] = new string('B', 64); break;
            case "target-pin": approval["Target"]!["Content"]!["PackVersion"] = "1.2.0"; break;
            case "future-approval":
                approval["ExpectedSourceRevision"] = 7;
                approval["CommittedTargetRevision"] = 8;
                break;
            case "eligible-pending": facts["Inputs"]!["constitution"] = 14; break;
            case "fabricated-answer": advancement["ClassChoices"]![0]!["Answers"]![0] = "fabricated"; break;
            case "duplicate-authority": facts["Choices"]![fixture.Mastery] = new JsonArray(); break;
            case "unknown-root-field": root["Unexpected"] = true; break;
            case "unknown-facts-field": facts["Unexpected"] = true; break;
            case "unknown-baseline-field": baseline["Unexpected"] = true; break;
            case "missing-field": advancement.AsObject().Remove("Entries"); break;
            case "null-resolution": baseline["Resolution"] = null; break;
        }
        json = root.ToJsonString();
        if (fault == "duplicate-version")
        {
            json = json.Replace("\"Version\":5", "\"Version\":5,\"Version\":5", StringComparison.Ordinal);
        }
        if (fault == "duplicate-root")
        {
            json = json[..^1] + ",\"Build\":" + root["Build"]!.ToJsonString() + "}";
        }
        if (fault == "malformed")
        {
            json = json[..^1];
        }
        await fixture.ReplaceAsync(json, testContext.CancellationToken, fault == "revision" ? 6 : null,
            fault == "row-pin" ? "1.2.0" : null);
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);

        var build = () => fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var edit = () => fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);

        await build.Should().ThrowAsync<Exception>();
        await edit.Should().ThrowAsync<Exception>();
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ActualV5Resolution_ReceiptFailureRollsBack_ThenSameOperationCommitsOnce(bool sqlServer)
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(sqlServer, testContext.CancellationToken, inactive: true);
        var pending = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        var operation = Operation(7);
        // Input while inactive remains pending; source restoration is the first eligible Reconcile.
        pending.AssignAbilityScores(fixture.Rules, new Dictionary<string, int> { ["constitution"] = 14 }, Stamp(operation), fixture.Provider);
        PersistedFighterV5Fixture.Baseline(pending.Build!.Composition)["Status"]!.GetValue<string>().Should().Be("pending");
        pending.SetSourceRestrictions(fixture.Rules, [PersistedFighterV5Fixture.Source], Stamp(operation), fixture.Provider);
        var resolved = PersistedFighterV5Fixture.Baseline(pending.Build.Composition);
        resolved["Resolution"]!["OperationId"]!.GetValue<string>().Should().Be(operation.OperationId.ToString("D"));
        resolved["Resolution"]!["Revision"]!.GetValue<long>().Should().Be(8);
        resolved["Resolution"]!["BaselineBase"]!.GetValue<int>().Should().Be(12);
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);
        await using (var context = new CharactersContext(fixture.Storage.Options))
        {
            await context.Database.ExecuteSqlRawAsync(sqlServer
                ? "CREATE TRIGGER [characters].[v5_receipt_fault] ON [characters].[character_edit_operations] AFTER INSERT AS THROW 51000, 'Injected receipt failure', 1;"
                : "CREATE TRIGGER v5_receipt_fault BEFORE INSERT ON character_edit_operations BEGIN SELECT RAISE(ABORT, 'Injected receipt failure'); END;",
                testContext.CancellationToken);
        }

        var failed = () => fixture.Edits.AcceptAsync(pending, operation, testContext.CancellationToken);
        await failed.Should().ThrowAsync<Exception>();
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        var reopened = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        PersistedFighterV5Fixture.Baseline(reopened.Build!.Composition)["Status"]!.GetValue<string>().Should().Be("pending");
        await using (var context = new CharactersContext(fixture.Storage.Options))
        {
            await context.Database.ExecuteSqlRawAsync(sqlServer
                ? "DROP TRIGGER [characters].[v5_receipt_fault]" : "DROP TRIGGER v5_receipt_fault", testContext.CancellationToken);
        }
        (await fixture.Edits.AcceptAsync(pending, operation, testContext.CancellationToken)).Should().BeTrue();
        (await fixture.Edits.AcceptAsync(pending, operation, testContext.CancellationToken)).Should().BeFalse();
        var accepted = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        accepted.Revision.Should().Be(8);
        var actual = PersistedFighterV5Fixture.Baseline(accepted.Character.Build!.Composition);
        actual.ToJsonString().Should().Be(resolved.ToJsonString());
        var built = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        PersistedFighterV5Fixture.Baseline(built.Build!.Composition).ToJsonString().Should().Be(resolved.ToJsonString());
        (await fixture.Edits.FindOperationAsync(fixture.CharacterId, fixture.Owner, operation.OperationId, testContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Which.AcceptedRevision.Should().Be(8);
        (await fixture.Edits.FindOperationAsync(fixture.CharacterId, Guid.NewGuid(), operation.OperationId, testContext.CancellationToken)).Should().BeNull();
        await using var verify = new CharactersContext(fixture.Storage.Options);
        var record = await verify.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
        record.Sheet.Should().BeNull();
        record.SheetRevision.Should().BeNull();
        (await verify.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(1);
    }

    [TestMethod]
    [DataRow("future")]
    [DataRow("before-approval")]
    [DataRow("reused-approval-operation")]
    [DataRow("missing-resolution")]
    [DataRow("numeric-tag")]
    public async Task GenuineResolvedV5_RejectsContradictoryResolutionThroughBothStores(string fault)
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken);
        var character = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        var operation = Operation(7);
        character.AssignAbilityScores(fixture.Rules, new Dictionary<string, int> { ["constitution"] = 14 }, Stamp(operation), fixture.Provider);
        (await fixture.Edits.AcceptAsync(character, operation, testContext.CancellationToken)).Should().BeTrue();
        var json = JsonNode.Parse(await fixture.JsonAsync(testContext.CancellationToken))!;
        var baseline = json["Facts"]!["Advancement"]!["MigrationBaseline"]!;
        switch (fault)
        {
            case "future": baseline["Resolution"]!["Revision"] = 9; break;
            case "before-approval": baseline["Resolution"]!["Revision"] = 6; break;
            case "reused-approval-operation": baseline["Resolution"]!["OperationId"] = fixture.Storage.Operation; break;
            case "missing-resolution": baseline.AsObject().Remove("Resolution"); break;
            case "numeric-tag": baseline["Status"] = 2; break;
        }
        await fixture.ReplaceAsync(json.ToJsonString(), testContext.CancellationToken, 8);
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);
        var build = () => fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var edit = () => fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        await build.Should().ThrowAsync<Exception>();
        await edit.Should().ThrowAsync<Exception>();
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task RealV5_CannotBypassMigrationThroughCreationOrMismatchedAcceptanceIdentity()
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken);
        var character = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);
        var creation = () => fixture.Builds.CreateAsync(character, testContext.CancellationToken);
        await creation.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
        var operation = Operation(7);
        character.AssignAbilityScores(fixture.Rules, new Dictionary<string, int> { ["constitution"] = 14 }, Stamp(operation), fixture.Provider);
        var json = JsonSerializer.SerializeToNode(character.Build!.Composition, character.Build.Composition.GetType())!;
        json["Facts"]!["Advancement"]!["MigrationBaseline"]!["Resolution"]!["OperationId"] = Guid.NewGuid();
        var decoded = fixture.Ruleset.DeserializePersistedComposition(json.ToJsonString());
        var substituted = Character.Reconstitute(character.Id, character.OwnerId, character.Name,
            new(fixture.Ruleset, PersistedFighterV5Fixture.Target, decoded), character.Navigation);
        substituted.Rename("Wrong acceptance identity", Stamp(operation));
        var rejected = () => fixture.Edits.AcceptAsync(substituted, operation, testContext.CancellationToken);
        await rejected.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task V5Preview_FinalPendingCandidateRejected_ReconciledCommitAndReplayPreserveFirstResolution()
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken);
        var operation = Operation(7);
        await fixture.Edits.PreparePreviewAsync(fixture.CharacterId, fixture.Owner, operation,
            _ => Task.FromResult("actual-input-14"), testContext.CancellationToken);
        var character = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);
        Task<Character> Unreconciled(Character current, string payload, EditAcceptanceCandidate stamp, CancellationToken token)
        {
            var candidate = fixture.Rules.AssignAbilities(current.Build!.Composition, new Dictionary<string, int> { ["constitution"] = 14 });
            var unsafeCharacter = Character.Reconstitute(current.Id, current.OwnerId, current.Name,
                new(fixture.Ruleset, PersistedFighterV5Fixture.Target, candidate), current.Navigation);
            unsafeCharacter.Rename("Unreconciled", stamp);
            return Task.FromResult(unsafeCharacter);
        }
        var rejected = () => fixture.Edits.ConfirmPreviewAsync(character, fixture.Owner, operation, Unreconciled, testContext.CancellationToken);
        await rejected.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        var calls = 0;
        Task<Character> Reconciled(Character current, string payload, EditAcceptanceCandidate stamp, CancellationToken token)
        {
            calls++;
            current.AssignAbilityScores(fixture.Rules, new Dictionary<string, int> { ["constitution"] = 14 }, stamp, fixture.Provider);
            return Task.FromResult(current);
        }
        var result = await fixture.Edits.ConfirmPreviewAsync(character, fixture.Owner, operation, Reconciled, testContext.CancellationToken);
        var replay = await fixture.Edits.ConfirmPreviewAsync(character, fixture.Owner, operation, Reconciled, testContext.CancellationToken);
        replay.Should().BeEquivalentTo(result);
        calls.Should().Be(1);
        var reopened = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        var baseline = PersistedFighterV5Fixture.Baseline(reopened.Build!.Composition);
        baseline["Resolution"]!["OperationId"]!.GetValue<string>().Should().Be(operation.OperationId.ToString("D"));
        baseline["Resolution"]!["BaselineBase"]!.GetValue<int>().Should().Be(12);
    }

    [TestMethod]
    public async Task GenuineV5MigrationCandidate_StrictDecodeAtomicRollbackCommitAndReplay()
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken);
        var targetJson = await fixture.JsonAsync(testContext.CancellationToken);
        var sourcePin = new CharacterContentBinding("srd-5.2.1", "0.2.0", PersistedFighterV5Fixture.Root);
        var source = JsonSerializer.SerializeToNode(fixture.Ruleset.Initialize(sourcePin), typeof(CharacterComposition))!;
        source["Facts"]!["Choices"] = JsonSerializer.SerializeToNode(new Dictionary<string, string[]>
        {
            [$"{PersistedFighterV5Fixture.Root}/class"] = [PersistedFighterV5Fixture.Fighter],
            [$"{PersistedFighterV5Fixture.Root}/class/{PersistedFighterV5Fixture.Fighter}/masteries"] =
                ["srd521:mastery:javelin", "srd521:mastery:flail"]
        });
        var sourceJson = source.ToJsonString();
        await using (var context = new CharactersContext(fixture.Storage.Options))
        {
            await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.PackId, sourcePin.PackId)
                .SetProperty(row => row.PackVersion, sourcePin.PackVersion)
                .SetProperty(row => row.Composition, sourceJson)
                .SetProperty(row => row.Revision, 6L)
                .SetProperty(row => row.SheetRevision, 6L)
                .SetProperty(row => row.OperationId, (Guid?)null), testContext.CancellationToken);
        }
        var pair = new CharacterMigrationPair("DND5E5", sourcePin, PersistedFighterV5Fixture.Target, "strict-v5-test-fixture", 1);
        var descriptor = new CharacterMigrationDescriptor(pair,
            Artifact("srd-5.2.1-reference.json", PersistedFighterV5Fixture.SourceDigest),
            Artifact("srd-5.2.1-f05-1.3.0.json", PersistedFighterV5Fixture.TargetDigest));
        var planner = new StrictV5FixturePlanner(pair, sourceJson, targetJson);
        var store = fixture.Storage.Store(planners: [planner], descriptors: [descriptor],
            rulesets: fixture.Rulesets, validators: fixture.Resolver,
            detailValidators: [new NeutralMigrationPreviewDetailValidator(pair)]);
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);
        var preview = await store.PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Storage.Operation, pair, testContext.CancellationToken);
        preview.ApprovalToken.Should().NotBeNullOrWhiteSpace();
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        await using (var context = new CharactersContext(fixture.Storage.Options))
        {
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER v5_migration_fault BEFORE INSERT ON character_edit_operations BEGIN SELECT RAISE(ABORT, 'Injected receipt failure'); END;",
                testContext.CancellationToken);
        }
        var fail = () => store.ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        await fail.Should().ThrowAsync<Exception>();
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        await using (var context = new CharactersContext(fixture.Storage.Options))
        {
            await context.Database.ExecuteSqlRawAsync("DROP TRIGGER v5_migration_fault", testContext.CancellationToken);
        }
        var confirmed = await store.ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        var replay = await store.ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        confirmed.AcceptedRevision.Should().Be(7);
        replay.Should().BeEquivalentTo(confirmed);
        var build = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        var edit = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        edit.Revision.Should().Be(7);
        var baseline = PersistedFighterV5Fixture.Baseline(build.Build!.Composition);
        baseline["Approval"]!["OperationId"]!.GetValue<string>().Should().Be(fixture.Storage.Operation.ToString("D"));
        baseline["Approval"]!["ExpectedSourceRevision"]!.GetValue<long>().Should().Be(6);
        baseline["Status"]!.GetValue<string>().Should().Be("pending");
        PersistedFighterV5Fixture.Baseline(edit.Character.Build!.Composition).ToJsonString().Should().Be(baseline.ToJsonString());
    }

    private static CharacterMigrationArtifact Artifact(string name, string digest)
    {
        using var stream = typeof(Starlights.RuleSets.DND5E5.Rules.Ruleset).Assembly
            .GetManifestResourceStream("Starlights.RuleSets.DND5E5.Content." + name)!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var bytes = memory.ToArray();
        return new(digest, _ => Task.FromResult(bytes.ToArray()));
    }

    [TestMethod]
    [DataRow(1, "1.0.0")]
    [DataRow(2, "1.1.0")]
    [DataRow(3, "1.2.0")]
    [DataRow(4, "1.3.0")]
    public async Task GenuineLegacyV1ToV4_UpcastEditSaveAndBothStoreReopenRemainCompatible(int version, string pin)
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken);
        var binding = new CharacterContentBinding("srd-5.2.1-f05", pin, PersistedFighterV5Fixture.Root);
        var json = JsonSerializer.SerializeToNode(fixture.Ruleset.Initialize(binding), typeof(CharacterComposition))!;
        json["Facts"]!["Advancement"]!["Version"] = version;
        await fixture.ReplaceAsync(json.ToJsonString(), testContext.CancellationToken, version: pin);
        var build = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        var edit = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        ((CharacterComposition)build.Build!.Composition).Facts!.Advancement!.Version.Should().Be(4);
        var operation = new CharacterEditOperationRequest(Guid.NewGuid(), "legacy-rename", binding, 7, new string('D', 64));
        edit.Character.Rename("Legacy preserved", Stamp(operation));
        (await fixture.Edits.AcceptAsync(edit.Character, operation, testContext.CancellationToken)).Should().BeTrue();
        build = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        edit = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        edit.Revision.Should().Be(8);
        build.Name.Should().Be("Legacy preserved");
        var saved = JsonNode.Parse(await fixture.JsonAsync(testContext.CancellationToken))!["Facts"]!["Advancement"]!;
        saved["Version"]!.GetValue<int>().Should().Be(4);
        saved.AsObject().ContainsKey("MigrationBaseline").Should().BeFalse();
        JsonSerializer.Serialize(build.Build!.Composition, build.Build.Composition.GetType())
            .Should().Be(JsonSerializer.Serialize(edit.Character.Build!.Composition, edit.Character.Build.Composition.GetType()));
    }

    [TestMethod]
    public async Task DormantClear_ActualSaveReopenRestoreDoesNotResurrectOrderedMastery()
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(false, testContext.CancellationToken, inactive: true);
        var character = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        var original = PersistedFighterV5Fixture.Baseline(character.Build!.Composition).ToJsonString();
        var clear = Operation(7);
        character.RecordChoice(fixture.Rules, fixture.Mastery, [], Stamp(clear), fixture.Provider);
        (await fixture.Edits.AcceptAsync(character, clear, testContext.CancellationToken)).Should().BeTrue();
        character = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        var restore = Operation(8);
        character.SetSourceRestrictions(fixture.Rules, [PersistedFighterV5Fixture.Source], Stamp(restore), fixture.Provider);
        (await fixture.Edits.AcceptAsync(character, restore, testContext.CancellationToken)).Should().BeTrue();
        var reopened = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        var facts = ((CharacterComposition)reopened.Build!.Composition).Facts!.Advancement!;
        facts.ClassChoices.Single().Answers.Should().BeEmpty();
        facts.Entries.Single().Active.Should().BeTrue();
        facts.HitPointGains.Should().BeEmpty();
        PersistedFighterV5Fixture.Baseline(reopened.Build.Composition).ToJsonString().Should().Be(original);
    }

    private static CharacterEditOperationRequest Operation(long revision)
    {
        return new(Guid.NewGuid(), "v5-context-edit", PersistedFighterV5Fixture.Target, revision, new string('C', 64));
    }

    private static EditAcceptanceCandidate Stamp(CharacterEditOperationRequest operation)
    {
        return EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision);
    }
}
