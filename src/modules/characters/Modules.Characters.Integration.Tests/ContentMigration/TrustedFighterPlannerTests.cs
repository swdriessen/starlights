using System.Text.Json;
using System.Collections.Immutable;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Building;

namespace Modules.Characters.Integration.Tests.ContentMigration;

/// <summary>Genuine exact-pair planner, protected confirmation, decoder and both stores.</summary>
[TestClass]
public sealed class TrustedFighterPlannerTests(TestContext testContext)
{
    [TestMethod]
    [DataRow(false, 0, 0)]
    [DataRow(false, 0, 1)]
    [DataRow(false, 0, 2)]
    [DataRow(false, 1, 0)]
    [DataRow(false, 1, 1)]
    [DataRow(false, 1, 2)]
    [DataRow(false, 2, 0)]
    [DataRow(false, 2, 1)]
    [DataRow(false, 2, 2)]
    [DataRow(true, 0, 1)]
    [DataRow(true, 1, 0)]
    [DataRow(true, 2, 2)]
    public async Task RealPlanner_PreviewCommitReplayAndBothStoreReopen(bool sqlServer, int state, int mastery)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(sqlServer, testContext.CancellationToken,
            input: state == 0 ? null : 14, inactive: state == 2, mastery: mastery);
        var storage = fixture.Storage;
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var store = fixture.Store();

        var preview = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);

        preview.ApprovalToken.Should().NotBeNullOrWhiteSpace();
        preview.Context!.Information.TargetValidation.Should().Be("valid");
        fixture.DetailValidator.IsAllowed(preview.Context.Information).Should().BeTrue();
        preview.Issues.Should().NotContain(issue => issue.Blocking);
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        var receipt = await store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        receipt.AcceptedRevision.Should().Be(7);
        var after = await storage.SnapshotAsync(testContext.CancellationToken);
        var build = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var edit = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var composition = (CharacterComposition)build.Build!.Composition;
        var facts = composition.Facts!;
        var baseline = PersistedFighterV5Fixture.Baseline(composition);

        build.Build.Content.Should().Be(fixture.Planner.Pair.Target);
        facts.Advancement!.Entries.Single().Active.Should().Be(state != 2);
        baseline["Approval"]!["OperationId"]!.GetValue<Guid>().Should().Be(storage.Operation);
        baseline["Approval"]!["OwnerId"]!.GetValue<Guid>().Should().Be(storage.Owner);
        baseline["Approval"]!["CharacterId"]!.GetValue<Guid>().Should().Be(storage.CharacterId);
        baseline["Approval"]!["ExpectedSourceRevision"]!.GetValue<long>().Should().Be(6);
        baseline["Resolution"]?["BaselineBase"]?.GetValue<int>().Should().Be(state == 1 ? 12 : null);
        facts.Advancement.HitPointGains.Should().BeEmpty();
        facts.Advancement.ClassChoices.Count.Should().Be(mastery == 0 ? 0 : 1);
        if (mastery != 0)
        {
            facts.Advancement.ClassChoices.Single().Answers.Should().Equal(mastery == 1
                ? Array.Empty<string>() : ["srd521:mastery:javelin", "srd521:mastery:flail"]);
        }
        JsonSerializer.Serialize(edit.Character.Build!.Composition, edit.Character.Build.Composition.GetType())
            .Should().Be(JsonSerializer.Serialize(composition));
        await using (var context = new CharactersContext(storage.Options))
        {
            var row = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            row.Sheet.Should().BeNull();
            row.SheetRevision.Should().BeNull();
            (await context.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(1);
        }
        (await store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation, preview.ApprovalToken!,
            testContext.CancellationToken)).Should().Be(receipt);
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(after);
    }

    [TestMethod]
    [DataRow("origin", "source.origin-undeclared", "Source.Composition#/Facts/Choices/private~1a~0b[é]#x")]
    [DataRow("member", "source.contract-invalid", "Source.Composition#/Facts/Private")]
    [DataRow("duplicate", "source.member-duplicate", "Source.Composition#/Facts/Inputs")]
    [DataRow("allocation", "source.contract-invalid", "Source.Composition#/Facts/WeaponId")]
    [DataRow("Advancement", "source.contract-invalid", "Source.Composition#/Facts/Advancement")]
    [DataRow("WieldIntents", "source.contract-invalid", "Source.Composition#/Facts/WieldIntents")]
    public async Task GenuineBlockedPreview_ReportsExactOwnerIssueAndWritesNothing(string mutation, string code, string path)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken, input: 14);
        var storage = fixture.Storage;
        await using (var context = new CharactersContext(storage.Options))
        {
            var row = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            var node = JsonNode.Parse(row.Composition)!;
            switch (mutation)
            {
                case "origin": node["Facts"]!["Choices"]!["private/a~b[é]#x"] = new JsonArray(); break;
                case "member": node["Facts"]!["Private"] = "secret"; break;
                case "allocation": node["Facts"]!["WeaponId"] = "missing-owned"; break;
                case "Advancement":
                case "WieldIntents": node["Facts"]![mutation] = null; break;
            }
            var json = mutation == "duplicate"
                ? row.Composition.Replace("\"Inputs\":", "\"Inputs\":{},\"\\u0049nputs\":", StringComparison.Ordinal)
                : node.ToJsonString();
            await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters.SetProperty(build => build.Composition, json),
                testContext.CancellationToken);
        }
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var preview = await fixture.Store().PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        preview.ApprovalToken.Should().BeNull();
        if (mutation is "Advancement" or "WieldIntents")
        {
            preview.Issues.Should().Contain(issue => issue.Code == "source-validation-invalid" && issue.Path == path && issue.Blocking);
            preview.Issues.Should().NotContain(issue => issue.Code == "source-classification-unresolved");
        }
        preview.Issues.Should().Contain(issue => issue.Code == code && issue.Path == path && issue.Blocking);
        fixture.DetailValidator.IsAllowed(preview.Context!.Information).Should().BeTrue();
        preview.Context.Information.Detail.GetRawText().Should().NotContain("private").And.NotContain("secret");
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow(false, "Advancement", "[]", "/Facts/Advancement")]
    [DataRow(true, "Advancement", "[]", "/Facts/Advancement")]
    [DataRow(false, "WieldIntents", "{}", "/Facts/WieldIntents")]
    [DataRow(true, "WieldIntents", "{}", "/Facts/WieldIntents")]
    [DataRow(false, "Advancement", "{\"Version\":4,\"Entries\":[7],\"ClassChoices\":[],\"HitPointGains\":[],\"AbilityIncreases\":[]}", "/Facts/Advancement/Entries/0")]
    [DataRow(true, "Advancement", "{\"Version\":4,\"Entries\":[7],\"ClassChoices\":[],\"HitPointGains\":[],\"AbilityIncreases\":[]}", "/Facts/Advancement/Entries/0")]
    [DataRow(false, "WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[7]}]", "/Facts/WieldIntents/0/HandIds/0")]
    [DataRow(true, "WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[7]}]", "/Facts/WieldIntents/0/HandIds/0")]
    [DataRow(false, "Advancement", "{\"Version\":4,\"Entries\":[],\"ClassChoices\":[],\"HitPointGains\":[],\"AbilityIncreases\":[],\"Private\":true}", "/Facts/Advancement/Private")]
    [DataRow(true, "WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\"hand\"],\"Private/Unknown~\":true}]", "/Facts/WieldIntents/0/Private~1Unknown~0")]
    [DataRow(true, "WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":null}]", "/Facts/WieldIntents")]
    [DataRow(false, "WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\"a\",\"a\"]}]", "/Facts/WieldIntents")]
    public async Task NonNullExtension_RealDecoderAndProtectedStoreRejectMalformedSourceWithoutWrite(
        bool sqlServer, string field, string extension, string pointer)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(sqlServer, testContext.CancellationToken, input: 14);
        var storage = fixture.Storage;
        var store = fixture.Store();
        var original = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        original.ApprovalToken.Should().NotBeNullOrWhiteSpace();
        await using (var context = new CharactersContext(storage.Options))
        {
            var row = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            var node = JsonNode.Parse(row.Composition)!;
            node["Facts"]![field] = JsonNode.Parse(extension);
            var json = node.ToJsonString();
            Action decode = () => fixture.Ruleset.Validate(fixture.Ruleset.DeserializePersistedComposition(json));
            var exception = decode.Should().Throw<Exception>().Which;
            (exception is JsonException or InvalidSavedBuildCompositionException).Should().BeTrue();
            await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters.SetProperty(build => build.Composition, json),
                testContext.CancellationToken);
        }
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var preview = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);

        preview.ApprovalToken.Should().BeNull();
        preview.Context!.Information.SourceClassification.Should().Be("invalid");
        preview.Context.Information.TargetValidation.Should().Be("not-evaluated");
        preview.Issues.Select(issue => issue.Code).Should().Equal("source-validation-invalid", "source.contract-invalid");
        preview.Issues.Should().OnlyContain(issue => issue.Blocking && issue.Path == "Source.Composition#" + pointer);
        fixture.DetailValidator.IsAllowed(preview.Context.Information).Should().BeTrue();
        Func<Task> confirm = () => store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            original.ApprovalToken!, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await store.FindReceiptAsync(storage.CharacterId, storage.Owner, storage.Operation, testContext.CancellationToken)).Should().BeNull();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow(false, "Advancement")]
    [DataRow(true, "Advancement")]
    [DataRow(false, "WieldIntents")]
    [DataRow(true, "WieldIntents")]
    public async Task DecoderValidUnsupportedExtension_StoreRemainsUnresolvedWithoutTokenOrWrite(bool sqlServer, string field)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(sqlServer, testContext.CancellationToken, input: 14);
        var storage = fixture.Storage;
        await using (var context = new CharactersContext(storage.Options))
        {
            var row = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            var node = JsonNode.Parse(row.Composition)!;
            node["Facts"]![field] = field == "Advancement"
                ? JsonSerializer.SerializeToNode(FighterAdvancementFacts.EmptySuccessor)
                : JsonNode.Parse("[{\"OwnedItemId\":\"unknown-origin\",\"HandIds\":[\"unknown-hand\"]}]");
            var json = node.ToJsonString();
            fixture.Ruleset.Validate(fixture.Ruleset.DeserializePersistedComposition(json));
            await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters.SetProperty(build => build.Composition, json),
                testContext.CancellationToken);
        }
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var store = fixture.Store();
        var preview = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);

        preview.ApprovalToken.Should().BeNull();
        preview.Context!.Information.SourceClassification.Should().Be("unresolved");
        preview.Issues.Select(issue => issue.Code).Should().Equal("source-classification-unresolved",
            field == "Advancement" ? "source.advancement-origin-unsupported" : "source.wield-origin-unsupported");
        preview.Issues.Should().OnlyContain(issue => issue.Blocking && issue.Path == "Source.Composition#/Facts/" + field);
        fixture.DetailValidator.IsAllowed(preview.Context.Information).Should().BeTrue();
        (await store.FindReceiptAsync(storage.CharacterId, storage.Owner, storage.Operation, testContext.CancellationToken)).Should().BeNull();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task KnownPreviewToActuallyUnknownSource_RecomputedPendingCannotUseOldApprovalOrWriteTarget()
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken, input: 14);
        var storage = fixture.Storage;
        var store = fixture.Store();
        var known = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        known.ApprovalToken.Should().NotBeNull();
        known.Context!.Information.Detail.GetProperty("Migration").GetProperty("HP").GetProperty("State").GetString().Should().Be("resolved");
        await using (var context = new CharactersContext(storage.Options))
        {
            var row = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            var node = JsonNode.Parse(row.Composition)!;
            node["Facts"]!["Inputs"] = new JsonObject();
            var json = node.ToJsonString();
            // Genuine source decoder remains valid; raw absence is not supplied zero.
            fixture.Ruleset.DeserializePersistedComposition(json).Should().NotBeNull();
            await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters.SetProperty(build => build.Composition, json),
                testContext.CancellationToken);
        }
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var pending = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        pending.Context!.Information.Detail.GetProperty("Migration").GetProperty("HP").GetProperty("State").GetString().Should().Be("pending");
        pending.Context.Information.Detail.GetProperty("Migration").GetProperty("HP").TryGetProperty("Evaluation", out _).Should().BeFalse();
        Func<Task> confirm = () => store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            known.ApprovalToken!, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        (await store.FindReceiptAsync(storage.CharacterId, storage.Owner, storage.Operation, testContext.CancellationToken)).Should().BeNull();
    }

    [TestMethod]
    public async Task ProtectedRecomputationRejectsChangedOwnerIssueLocationFromActualPlanner()
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken, input: 14);
        var storage = fixture.Storage;
        var planner = new IssueLocationDrift(fixture.Planner);
        var store = fixture.Store(planners: [planner]);
        var preview = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            planner.Pair, testContext.CancellationToken);
        preview.ApprovalToken.Should().NotBeNull();
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        planner.Drift = true;
        Func<Task> confirm = () => store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task DiceViaNamedTargetSelectionAndChangedPackageChoice_PreserveActualReceiptHistory()
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken,
            input: 14, soldierReceipt: true);
        var storage = fixture.Storage;
        var source = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var original = JsonSerializer.Serialize(((CharacterComposition)source.Build!.Composition).Facts!.Receipts);
        var preview = await fixture.Store().PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        preview.ApprovalToken.Should().NotBeNullOrWhiteSpace();
        await fixture.Store().ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        var target = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var facts = ((CharacterComposition)target.Build!.Composition).Facts!;
        JsonSerializer.Serialize(facts.Receipts).Should().Be(original);
        facts.Receipts.Single().OptionId.Should().Be("srd521:soldier-package:a");
        facts.Receipts.Single().Items.Should().Contain(item => item.ElementId == "srd521:gaming-set:dice");
        facts.Choices[PersistedFighterV5Fixture.Root + "/background/srd521:background:soldier/equipment"]
            .Should().Equal("srd521:soldier-package:b");
        (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken)).Should().NotBeNull();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task GenuinePlannerRollback_PreservesSourceAndAllowsSameOperationRetry(bool sqlServer)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(sqlServer, testContext.CancellationToken,
            input: 14, increase: true);
        var storage = fixture.Storage;
        var preview = await fixture.Store().PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        preview.ApprovalToken.Should().NotBeNull();
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var options = new DbContextOptionsBuilder<CharactersContext>(storage.Options)
            .AddInterceptors(new MigrationCommitFault { FailBeforeCommit = true }).Options;
        Func<Task> confirm = () => fixture.Store(options).ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);

        await confirm.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        (await fixture.Store().FindReceiptAsync(storage.CharacterId, storage.Owner, storage.Operation,
            testContext.CancellationToken)).Should().BeNull();
        var accepted = await fixture.Store().ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        accepted.AcceptedRevision.Should().Be(7);
        var reopened = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        PersistedFighterV5Fixture.Baseline(reopened.Build!.Composition)["Resolution"]!["BaselineBase"]!.GetValue<int>().Should().Be(13);
    }

    [TestMethod]
    public async Task OwnerAndStaleSourceCannotWrite_AndIndependentDetailIsRequired()
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken, input: 14);
        var storage = fixture.Storage;
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var wrong = await fixture.Store().PreviewAsync(storage.CharacterId, Guid.NewGuid(), storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        wrong.ApprovalToken.Should().BeNull();
        wrong.Context.Should().BeNull();
        (await fixture.Store(validators: []).PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken)).ApprovalToken.Should().BeNull();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        var preview = await fixture.Store().PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        await using (var context = new CharactersContext(storage.Options))
        {
            await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Revision, 7L),
                testContext.CancellationToken);
        }
        var changed = await storage.SnapshotAsync(testContext.CancellationToken);
        Func<Task> stale = () => fixture.Store().ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        await stale.Should().ThrowAsync<CharacterOperationConflictException>();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(changed);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OwnerPreviewReportsWeaponReadinessWithoutWritingOrInventingHands(bool inactive)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken,
            input: 14, inactive: inactive, weapon: true);
        var storage = fixture.Storage;
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var preview = await fixture.Store().PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);

        preview.ApprovalToken.Should().NotBeNullOrWhiteSpace();
        preview.Issues.Should().Contain(issue => issue.Code == "weapon.wield-intent-required" && !issue.Blocking
            && issue.Path.StartsWith("Target.Composition#/Facts/Receipts/0/Items/", StringComparison.Ordinal));
        preview.Context!.Information.Detail.GetProperty("CandidateReadiness").GetProperty("SheetReady").GetBoolean().Should().BeFalse();
        preview.Context.Information.Detail.GetProperty("CandidateReadiness").GetProperty("WeaponAssignment").GetString().Should().Be("required");
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        await fixture.Store().ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        var character = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        ((CharacterComposition)character.Build!.Composition).Facts!.WieldIntents.Should().BeEmpty();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PersistedPending_ResolvesOnlyFirstAcceptedEligibleEdit_ReplayRetainsOriginalOutcome(bool inactive)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken,
            input: inactive ? 14 : null, inactive: inactive, mastery: 1);
        var storage = fixture.Storage;
        var preview = await fixture.Store().PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        var receipt = await fixture.Store().ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var character = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!.Character;
        var original = PersistedFighterV5Fixture.Baseline(character.Build!.Composition);
        var operation = new CharacterEditOperationRequest(Guid.NewGuid(), "planner-later-edit", fixture.Planner.Pair.Target, 7, new string('C', 64));
        var stamp = EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision);
        if (inactive)
        {
            character.SetSourceRestrictions(fixture.TargetRules, [PersistedFighterV5Fixture.Source], stamp, fixture.Provider);
        }
        else
        {
            character.AssignAbilityScores(fixture.TargetRules, new Dictionary<string, int> { ["constitution"] = 14 }, stamp, fixture.Provider);
        }
        // A stale rejected acceptance must not persist the in-memory resolution.
        Func<Task> rejected = () => fixture.Edits.AcceptAsync(character, operation with { ExpectedRevision = 6 }, testContext.CancellationToken);
        await rejected.Should().ThrowAsync<InvalidOperationException>();
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        (await fixture.Edits.AcceptAsync(character, operation, testContext.CancellationToken)).Should().BeTrue();
        var reopened = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var baseline = PersistedFighterV5Fixture.Baseline(reopened.Build!.Composition);
        baseline["Approval"]!.ToJsonString().Should().Be(original["Approval"]!.ToJsonString());
        baseline["EntryId"]!.ToJsonString().Should().Be(original["EntryId"]!.ToJsonString());
        baseline["BaselineId"]!.ToJsonString().Should().Be(original["BaselineId"]!.ToJsonString());
        baseline["Resolution"]!["OperationId"]!.GetValue<Guid>().Should().Be(operation.OperationId);
        baseline["Resolution"]!["Revision"]!.GetValue<long>().Should().Be(8);
        baseline["Resolution"]!["BaselineBase"]!.GetValue<int>().Should().Be(12);
        // AC-13: later actual effective increases change current adjustment, not
        // the accepted starting baseline or its operation/revision/provenance.
        var later = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!.Character;
        var increase = new CharacterEditOperationRequest(Guid.NewGuid(), "planner-effective-increase", fixture.Planner.Pair.Target, 8, new string('D', 64));
        var increaseStamp = EditAcceptanceCandidate.Create(increase.OperationId, increase.ExpectedRevision);
        later.RecordChoice(fixture.TargetRules, PersistedFighterV5Fixture.Root + "/background",
            ["srd521:background:soldier"], increaseStamp, fixture.Provider);
        later.RecordChoice(fixture.TargetRules, PersistedFighterV5Fixture.Root + "/background/srd521:background:soldier/ability-increases",
            ["srd521:soldier-increases:con-str"], increaseStamp, fixture.Provider);
        (await fixture.Edits.AcceptAsync(later, increase, testContext.CancellationToken)).Should().BeTrue();
        var adjusted = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        PersistedFighterV5Fixture.Baseline(adjusted.Build!.Composition).ToJsonString().Should().Be(baseline.ToJsonString());
        fixture.TargetRules.View(adjusted.Build.Composition).Statistics.Single(statistic => statistic.Id == "hit-points").Value.Should().Be(13);
        var after = await storage.SnapshotAsync(testContext.CancellationToken);
        (await fixture.Store().ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken)).Should().Be(receipt);
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(after);
    }

    [TestMethod]
    public async Task GenuineMigratedDormantClear_ReopensAndRestoresWithoutMasteryResurrectionOrDuplicateGain()
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(false, testContext.CancellationToken, input: 14, mastery: 2);
        var storage = fixture.Storage;
        var preview = await fixture.Store().PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            fixture.Planner.Pair, testContext.CancellationToken);
        await fixture.Store().ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        var character = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!.Character;
        var original = PersistedFighterV5Fixture.Baseline(character.Build!.Composition).ToJsonString();
        var choice = ((CharacterComposition)character.Build.Composition).Facts!.Advancement!.ClassChoices.Single();
        var selection = FighterChoiceIdentity.Selection(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId);
        var deactivate = new CharacterEditOperationRequest(Guid.NewGuid(), "planner-deactivate", fixture.Planner.Pair.Target, 7, new string('D', 64));
        character.SetSourceRestrictions(fixture.TargetRules, [], EditAcceptanceCandidate.Create(deactivate.OperationId, 7), fixture.Provider);
        (await fixture.Edits.AcceptAsync(character, deactivate, testContext.CancellationToken)).Should().BeTrue();
        character = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!.Character;
        var clear = new CharacterEditOperationRequest(Guid.NewGuid(), "planner-clear-dormant", fixture.Planner.Pair.Target, 8, new string('E', 64));
        character.RecordChoice(fixture.TargetRules, selection, [], EditAcceptanceCandidate.Create(clear.OperationId, 8), fixture.Provider);
        (await fixture.Edits.AcceptAsync(character, clear, testContext.CancellationToken)).Should().BeTrue();
        character = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!.Character;
        var restore = new CharacterEditOperationRequest(Guid.NewGuid(), "planner-restore", fixture.Planner.Pair.Target, 9, new string('F', 64));
        character.SetSourceRestrictions(fixture.TargetRules, [PersistedFighterV5Fixture.Source],
            EditAcceptanceCandidate.Create(restore.OperationId, 9), fixture.Provider);
        (await fixture.Edits.AcceptAsync(character, restore, testContext.CancellationToken)).Should().BeTrue();
        var reopened = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var facts = ((CharacterComposition)reopened.Build!.Composition).Facts!;
        facts.Advancement!.Entries.Should().ContainSingle(entry => entry.Active);
        facts.Advancement.ClassChoices.Single().Answers.Should().BeEmpty();
        facts.Advancement.HitPointGains.Should().BeEmpty();
        PersistedFighterV5Fixture.Baseline(reopened.Build.Composition).ToJsonString().Should().Be(original);
    }

    // A test-only adversarial wrapper around the actual planner, not a production
    // validation bypass. R7 must reject even schema-valid changed private issue paths.
    private sealed class IssueLocationDrift(ICharacterMigrationPlanner actual) : ICharacterMigrationPlanner
    {
        internal bool Drift { get; set; }
        public CharacterMigrationPair Pair => actual.Pair;
        public async Task<CharacterMigrationPlan> PlanAsync(CharacterMigrationPlanningContext context,
            ImmutableArray<byte> sourceArtifact, ImmutableArray<byte> targetArtifact, CancellationToken cancellationToken)
        {
            var plan = await actual.PlanAsync(context, sourceArtifact, targetArtifact, cancellationToken);
            return !Drift ? plan : plan with
            {
                Issues = plan.Issues.Select((issue, index) => index == 0 ? issue with { Path = issue.Path + "/drift" } : issue).ToArray()
            };
        }
    }
}
