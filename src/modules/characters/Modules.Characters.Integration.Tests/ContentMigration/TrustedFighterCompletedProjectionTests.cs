using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.ContentMigration;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Modules.Characters.Integration.Tests.ContentMigration;

[TestClass]
public sealed class TrustedFighterCompletedProjectionTests(TestContext testContext)
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RealComparisonGuard_RejectsFaultedProjection_NoPreviewTokenOrWrite(bool sqlServer)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(sqlServer, testContext.CancellationToken,
            input: 14, mastery: 2);
        var fault = new CompletedProjectionFault { Enabled = true };
        var planner = await Planner(fixture, fault);
        var storage = fixture.Storage;
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        var store = fixture.Store(planners: [planner]);

        var preview = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            planner.Pair, testContext.CancellationToken);

        fault.Calls.Should().Be(1);
        fault.FaultedCalls.Should().Be(1);
        AssertComparisonRejection(preview);
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        (await store.FindReceiptAsync(storage.CharacterId, storage.Owner, storage.Operation, testContext.CancellationToken)).Should().BeNull();
        var build = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var edit = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        build.Build!.Content.Should().Be(planner.Pair.Source);
        edit.Character.Build!.Content.Should().Be(planner.Pair.Source);
        ((CharacterComposition)build.Build.Composition).Facts!.Inputs["constitution"].Should().Be(14);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ProtectedConfirmation_RecomputesFaultedProjection_RollsBackThenExactRetryAndReplay(bool sqlServer)
    {
        await using var fixture = await TrustedFighterPlannerFixture.CreateAsync(sqlServer, testContext.CancellationToken,
            input: 14, mastery: 2);
        var fault = new CompletedProjectionFault();
        var planner = await Planner(fixture, fault);
        var storage = fixture.Storage;
        var store = fixture.Store(planners: [planner]);
        var preview = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation,
            planner.Pair, testContext.CancellationToken);
        preview.ApprovalToken.Should().NotBeNullOrWhiteSpace();
        preview.Context!.Information.Detail.GetProperty("Migration").GetProperty("HP").GetProperty("State").GetString().Should().Be("resolved");
        var before = await storage.SnapshotAsync(testContext.CancellationToken);
        fault.Enabled = true;
        var blocked = await store.PreviewAsync(storage.CharacterId, storage.Owner, storage.Operation, planner.Pair, testContext.CancellationToken);
        AssertComparisonRejection(blocked);
        Func<Task> confirm = () => store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);

        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        fault.Calls.Should().Be(3);
        fault.FaultedCalls.Should().Be(2, "preview and protected confirmation both reach the actual comparison guard");
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        (await store.FindReceiptAsync(storage.CharacterId, storage.Owner, storage.Operation, testContext.CancellationToken)).Should().BeNull();

        fault.Enabled = false;
        var receipt = await store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);
        receipt.AcceptedRevision.Should().Be(7);
        var build = (await fixture.Builds.GetAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        var edit = (await fixture.Edits.ReadAsync(storage.CharacterId, storage.Owner, testContext.CancellationToken))!;
        build.Build!.Content.Should().Be(planner.Pair.Target);
        edit.Character.Build!.Content.Should().Be(planner.Pair.Target);
        var baseline = PersistedFighterV5Fixture.Baseline(build.Build.Composition);
        baseline["Approval"]!["OperationId"]!.GetValue<Guid>().Should().Be(storage.Operation);
        baseline["Approval"]!["ExpectedSourceRevision"]!.GetValue<long>().Should().Be(6);
        baseline["Resolution"]!["OperationId"]!.GetValue<Guid>().Should().Be(storage.Operation);
        baseline["Resolution"]!["Revision"]!.GetValue<long>().Should().Be(7);
        baseline["Resolution"]!["BaselineBase"]!.GetValue<int>().Should().Be(12);
        var after = await storage.SnapshotAsync(testContext.CancellationToken);
        (await store.ConfirmAsync(storage.CharacterId, storage.Owner, storage.Operation, preview.ApprovalToken!,
            testContext.CancellationToken)).Should().Be(receipt);
        fault.Calls.Should().Be(4, "receipt replay must not re-evaluate or perform another write");
        (await storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(after);
    }

    private static void AssertComparisonRejection(CharacterMigrationPreview preview)
    {
        preview.ApprovalToken.Should().BeNull();
        preview.Context!.Readiness.Should().Be("blocked");
        preview.Context.Information.TargetValidation.Should().Be("unresolved");
        preview.Issues.Select(issue => issue.Code).Should().Equal("target-representation-unresolved", "target.constitution-evaluation-mismatch");
        preview.Issues.Should().OnlyContain(issue => issue.Blocking && issue.Path == "Target.Composition#/Facts/Inputs/constitution");
    }

    private async Task<ICharacterMigrationPlanner> Planner(TrustedFighterPlannerFixture fixture, CompletedProjectionFault fault)
    {
        var source = ImmutableArray.CreateRange(await fixture.Descriptor.Source.LoadAsync(testContext.CancellationToken));
        var target = ImmutableArray.CreateRange(await fixture.Descriptor.Target.LoadAsync(testContext.CancellationToken));
        // Reflection is confined to this test-owned instance of the existing internal
        // planner seam. No friend assembly, public registration option, DI consumer,
        // shared contract or production fault flag is added.
        var type = typeof(FighterMigrationRegistration).Assembly.GetType(
            "Starlights.RuleSets.DND5E5.Building.Migration.FighterMigrationPlanner", throwOnError: true)!;
        var planner = (ICharacterMigrationPlanner)Activator.CreateInstance(type,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, binder: null,
            args: [source, target, (Func<BuildRules, ICharacterComposition, BuildView>)fault.Project],
            culture: CultureInfo.InvariantCulture)!;
        planner.Pair.Should().Be(fixture.Planner.Pair);
        return planner;
    }

    // A deliberately wrong completed projection, calculated by the real DND engine
    // from another valid snapshot. Actual bound candidate and verified bytes stay intact.
    private sealed class CompletedProjectionFault
    {
        internal bool Enabled { get; set; }
        internal int Calls { get; private set; }
        internal int FaultedCalls { get; private set; }

        internal BuildView Project(BuildRules rules, ICharacterComposition composition)
        {
            Calls++;
            var before = JsonSerializer.Serialize(composition, composition.GetType());
            var actual = rules.View(composition);
            actual.Abilities.Single(ability => ability.Id == "constitution").Modifier.Should().Be(2);
            if (!Enabled)
            {
                return actual;
            }
            FaultedCalls++;
            var alternate = rules.AssignAbilities(composition, new Dictionary<string, int>());
            var decoded = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize(alternate, alternate.GetType()));
            rules.Validate(decoded);
            var view = rules.View(decoded);
            view.Abilities.Single(ability => ability.Id == "constitution").IsFallback.Should().BeTrue();
            ((CharacterComposition)composition).Facts!.Inputs["constitution"].Should().Be(14);
            JsonSerializer.Serialize(composition, composition.GetType()).Should().Be(before);
            return view;
        }
    }
}
