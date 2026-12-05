using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.DND5E5.Building;

namespace Modules.Characters.Integration.Tests.ContentMigration;

/// <summary>
/// Verifies read-only pending readiness through the genuine decoder and both persistence stores.
/// </summary>
[TestClass]
public sealed class PersistedFighterReadinessTests(TestContext testContext)
{
    /// <summary>
    /// Verifies reopen and protected Source restoration preserve baseline and empty mastery intent.
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task BothRealStores_ReopenPendingReadinessWithoutWritingOrResolving(bool sqlServer, bool excludeSource)
    {
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(sqlServer,
            testContext.CancellationToken, masteryState: 1);
        var original = fixture.Ruleset.DeserializePersistedComposition(await fixture.JsonAsync(testContext.CancellationToken));
        var baseline = PersistedFighterV5Fixture.Baseline(original).ToJsonString();
        var human = fixture.Rules.RecordChoice(original, $"{PersistedFighterV5Fixture.Root}/species", ["srd521:species:human"]);
        var equipment = $"{PersistedFighterV5Fixture.Root}/class/{PersistedFighterV5Fixture.Fighter}/equipment";
        var chosen = fixture.Rules.RecordChoice(human, equipment, ["srd521:fighter-package:a"]);
        var acquired = fixture.Rules.ClaimEquipment(chosen, equipment);
        var facts = BuildRules.Facts(acquired);
        var weapon = facts.Receipts.SelectMany(receipt => receipt.Items)
            .Single(item => item.ElementId == "srd521:item:greatsword");
        // Intentional persisted migration-state preset: preserve source allocation,
        // never call a target wield edit to manufacture hands.
        var allocated = new CharacterComposition(new("awaiting-choices"),
            new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, weapon.Id,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement, []));
        var json = JsonSerializer.Serialize(allocated);
        fixture.Ruleset.DeserializePersistedComposition(json).Should().NotBeNull();
        await using (var context = new CharactersContext(fixture.Storage.Options))
        {
            await context.Set<CharacterBuildRecord>().Where(row => row.CharacterId == new CharacterId(fixture.CharacterId))
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.Composition, json), testContext.CancellationToken);
        }
        if (excludeSource)
        {
            var snapshot = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
            var operation = new CharacterEditOperationRequest(Guid.NewGuid(), "readiness-source-edit",
                PersistedFighterV5Fixture.Target, 7, new string('E', 64));
            snapshot.Character.SetSourceRestrictions(fixture.Rules, [],
                EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision), fixture.Provider);
            (await fixture.Edits.AcceptAsync(snapshot.Character, operation, testContext.CancellationToken)).Should().BeTrue();
        }
        var beforeRead = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);
        var build = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        var edit = (await fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
        foreach (var composition in new[] { build.Build!.Composition, edit.Character.Build!.Composition })
        {
            var view = fixture.Rules.View(composition);
            view.SheetReady.Should().BeFalse();
            view.ReadinessIssues.Should().ContainSingle(value => value.Code == "weapon.wield-intent-required")
                .Which.Subject.Id.Should().Be(weapon.Id);
            view.ReadinessIssues.Should().ContainSingle(value => value.Code == "migration.hp-pending");
            view.ReadinessIssues.Should().NotContain(value => value.Code == "weapon.reference-unresolved");
            if (excludeSource)
            {
                view.ReadinessIssues.Should().Contain(value => value.Code == "decision.unavailable");
                view.ReadinessIssues.Should().Contain(value => value.Code == "wield.context-unavailable");
            }
            BuildRules.Facts(composition).WieldIntents.Should().BeEmpty();
            PersistedFighterV5Fixture.Baseline(composition).ToJsonString().Should().Be(baseline);
        }
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(beforeRead);
        if (excludeSource)
        {
            var operation = new CharacterEditOperationRequest(Guid.NewGuid(), "readiness-source-restore",
                PersistedFighterV5Fixture.Target, 8, new string('F', 64));
            edit.Character.SetSourceRestrictions(fixture.Rules, ["source:srd-5.2.1"],
                EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision), fixture.Provider);
            (await fixture.Edits.AcceptAsync(edit.Character, operation, testContext.CancellationToken)).Should().BeTrue();
            var restored = (await fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!;
            var composition = restored.Build!.Composition;
            var factsAfter = BuildRules.Facts(composition);
            factsAfter.Advancement!.Entries.Should().ContainSingle().Which.Active.Should().BeTrue();
            factsAfter.Advancement.ClassChoices.Should().ContainSingle().Which.Answers.Should().BeEmpty();
            factsAfter.WieldIntents.Should().BeEmpty();
            PersistedFighterV5Fixture.Baseline(composition).ToJsonString().Should().Be(baseline);
            var readiness = fixture.Rules.View(composition).ReadinessIssues;
            readiness.Should().Contain(value => value.Code == "weapon.wield-intent-required");
            readiness.Should().Contain(value => value.Code == "migration.hp-pending");
            readiness.Should().NotContain(value => value.Code == "decision.unavailable"
                || value.Code == "weapon.reference-unresolved" || value.Code == "wield.context-unavailable");
        }
    }
}
