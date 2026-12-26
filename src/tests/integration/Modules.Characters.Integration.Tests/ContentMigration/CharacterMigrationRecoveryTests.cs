using AwesomeAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Modules.Characters.Integration.Tests.ContentMigration;

[TestClass]
public sealed class CharacterMigrationRecoveryTests(TestContext testContext)
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task LostCommitResponse_IsResolvedByOwnerScopedReceiptWithoutAnotherWrite(bool loseLookup)
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var fault = new MigrationCommitFault { FailAfterCommit = true };
        var options = new DbContextOptionsBuilder<CharactersContext>(fixture.Options)
            .AddInterceptors(fault, new MigrationLookupFault(() => loseLookup && fault.Committed)).Options;
        var store = fixture.Store(options: options);
        if (loseLookup)
        {
            Func<Task> confirm = () => store.ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
                token, testContext.CancellationToken);
            await confirm.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>();
        }
        else
        {
            (await store.ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
                token, testContext.CancellationToken)).AcceptedRevision.Should().Be(1);
        }
        var resolved = await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken);
        resolved.Should().NotBeNull();
        var committed = await fixture.SnapshotAsync(testContext.CancellationToken);
        (await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation, token,
            testContext.CancellationToken)).Should().Be(resolved);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(committed);
    }

    [TestMethod]
    public async Task FailedCommit_RollsBackAndRetainsOperationIdentityForResolution()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        var options = new DbContextOptionsBuilder<CharactersContext>(fixture.Options)
            .AddInterceptors(new MigrationCommitFault { FailBeforeCommit = true }).Options;
        Func<Task> confirm = () => fixture.Store(options: options).ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        (await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken)).Should().BeNull();
    }

    [TestMethod]
    public async Task InitialReceiptLookupOutage_IsOutcomeUnknownAndNeverAttemptsAWrite()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        var options = new DbContextOptionsBuilder<CharactersContext>(fixture.Options)
            .AddInterceptors(new MigrationLookupFault(() => true)).Options;
        Func<Task> confirm = () => fixture.Store(options: options).ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        fixture.Planner.Calls.Should().Be(1);
    }

    [TestMethod]
    public async Task RevokedKey_NeverAuthorizesExactReplay_ButIndependentOwnedLookupRetainsOutcome()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var accepted = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        fixture.KeyServices.GetRequiredService<IKeyManager>().RevokeAllKeys(DateTimeOffset.UtcNow.AddMinutes(1), "Owned test key revocation");
        var revoked = DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(fixture.DirectoryPath, "keys")));
        Func<Task> replay = () => fixture.Store(protection: revoked).ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);
        await replay.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.Store(protection: revoked).FindReceiptAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, testContext.CancellationToken)).Should().Be(accepted);
    }

    [TestMethod]
    public async Task ImmutableReceiptSurvivesExistingCompletionAndRestartRecovery()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var accepted = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        var edits = new CharacterEditStore(fixture.Factory, fixture.Rulesets, fixture.Validators,
            NullLogger<CharacterEditStore>.Instance);
        await edits.FailInterruptedAsync(testContext.CancellationToken);
        (await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken)).Should().Be(accepted);
        (await edits.FindOperationAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken)).Should().Be(accepted);
        await using var mutate = new CharactersContext(fixture.Options);
        var receipt = await mutate.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
        receipt.CapabilityPayload = "{}";
        receipt.CapabilityPayloadDigest = CharacterOperationPayload.Digest("{}");
        Func<Task> change = () => mutate.SaveChangesAsync(testContext.CancellationToken);
        await change.Should().ThrowAsync<InvalidOperationException>();
        mutate.Entry(receipt).State = EntityState.Unchanged;
        mutate.Remove(receipt);
        Func<Task> delete = () => mutate.SaveChangesAsync(testContext.CancellationToken);
        await delete.Should().ThrowAsync<InvalidOperationException>();
    }

    [TestMethod]
    public async Task ExistingV2OperationKeyAndAcceptedRevisionCollision_BothPreserveSource()
    {
        foreach (var sameOperation in new[] { false, true })
        {
            await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
            var token = await fixture.PreviewAsync(testContext.CancellationToken);
            await using (var insert = new CharactersContext(fixture.Options))
            {
                insert.Add(new CharacterEditOperationRecord
                {
                    CharacterId = new CharacterId(fixture.CharacterId),
                    OperationId = sameOperation ? fixture.Operation : Guid.NewGuid(),
                    FingerprintVersion = 2, Fingerprint = new string('A', 64), OperationOrigin = "direct",
                    OperationKind = "existing-edit", ExpectedRevision = 0, Revision = 1,
                    LifecycleState = CharacterEditOperationLifecycle.Accepted, Status = "ready"
                });
                await insert.SaveChangesAsync(testContext.CancellationToken);
            }
            var before = await fixture.SnapshotAsync(testContext.CancellationToken);
            Func<Task> confirm = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
                fixture.Operation, token, testContext.CancellationToken);
            if (sameOperation)
            {
                await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
            }
            else
            {
                await confirm.Should().ThrowAsync<DbUpdateException>();
            }
            (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExistingDirectAndSavedPreviewEdits_RetainPinsAndV2ReceiptBehavior(bool sqlServer)
    {
        await using var fixture = await MigrationFixture.CreateAsync(sqlServer, testContext.CancellationToken);
        var edits = new CharacterEditStore(fixture.Factory, fixture.Rulesets, fixture.Validators,
            NullLogger<CharacterEditStore>.Instance);
        var state = await edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var direct = new CharacterEditOperationRequest(Guid.NewGuid(), "neutral-direct", fixture.Pair.Source, 0, new string('D', 64));
        state!.Character.EnsureNavigation("concept", EditAcceptanceCandidate.Create(direct.OperationId, 0));
        (await edits.AcceptAsync(state.Character, direct, testContext.CancellationToken)).Should().BeTrue();
        (await edits.FindOperationAsync(fixture.CharacterId, fixture.Owner, direct.OperationId,
            testContext.CancellationToken)).Should().BeOfType<CharacterAcceptedOperationReceipt>();
        var preview = new CharacterEditOperationRequest(Guid.NewGuid(), "neutral-preview", fixture.Pair.Source, 1, new string('E', 64));
        await edits.PreparePreviewAsync(fixture.CharacterId, fixture.Owner, preview,
            _ => Task.FromResult("{}"), testContext.CancellationToken);
        state = await edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var accepted = await edits.ConfirmPreviewAsync(state!.Character, fixture.Owner, preview,
            (character, _, acceptance, _) =>
            {
                character.EnsureNavigation("concept", acceptance);
                return Task.FromResult(character);
            }, testContext.CancellationToken);
        accepted.Should().BeOfType<CharacterAcceptedOperationReceipt>().Which.AcceptedRevision.Should().Be(2);
        var current = await edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        current!.Character.Build!.Content.Should().Be(fixture.Pair.Source);
        await using var verify = new CharactersContext(fixture.Options);
        (await verify.Set<CharacterEditOperationRecord>().ToArrayAsync(testContext.CancellationToken))
            .Should().OnlyContain(row => row.FingerprintVersion == 2 && row.OwnerIdAtAcceptance == null);
    }

    [TestMethod]
    public async Task ExistingCompletionPublishesOnlyTargetRevisionSheet_WithoutChangingOriginalMigrationOutcome()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var accepted = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        var edits = new CharacterEditStore(fixture.Factory, fixture.Rulesets, fixture.Validators,
            NullLogger<CharacterEditStore>.Instance);
        await edits.CompleteAsync(fixture.CharacterId, 1, fixture.Operation, "target-sheet", null, testContext.CancellationToken);
        var current = await edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        current!.Character.Build!.Content.Should().Be(fixture.Pair.Target);
        current.Sheet.Should().Be("target-sheet");
        current.SheetRevision.Should().Be(1);
        (await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken)).Should().Be(accepted);
    }

    [TestMethod]
    public async Task SqlServerUpgrade_PreservesV1V2Schemas_AndDowngradeCannotDiscardV3()
    {
        await using var fixture = await MigrationFixture.CreateAsync(true, testContext.CancellationToken, migrationUpgrade: true);
        var oldId = Guid.NewGuid();
        var previewId = Guid.NewGuid();
        await using (var seed = new CharactersContext(fixture.Options))
        {
            await seed.Database.ExecuteSqlAsync($"""
                INSERT INTO [characters].[character_edit_operations]
                ([character_id],[operation_id],[revision],[fingerprint],[fingerprint_version],[operation_origin],[lifecycle_state],[status])
                VALUES ({fixture.CharacterId},{oldId},7,{new string('A', 64)},1,'unknown','Accepted','ready');
                INSERT INTO [characters].[character_edit_operations]
                ([character_id],[operation_id],[fingerprint],[fingerprint_version],[operation_origin],[operation_kind],
                [expected_revision],[lifecycle_state],[capability_payload],[capability_payload_digest])
                VALUES ({fixture.CharacterId},{previewId},{new string('B', 64)},2,'unknown','old-preview',0,
                'PreviewReady',{"{}"},{CharacterOperationPayload.Digest("{}")});
                """, testContext.CancellationToken);
            await seed.Database.MigrateAsync(testContext.CancellationToken);
            seed.Database.HasPendingModelChanges().Should().BeFalse();
            var old = await seed.Set<CharacterEditOperationRecord>().SingleAsync(row => row.OperationId == oldId, testContext.CancellationToken);
            old.ValidateLifecycle();
            old.OwnerIdAtAcceptance.Should().BeNull();
            old.Revision.Should().Be(7);
            var preview = await seed.Set<CharacterEditOperationRecord>().SingleAsync(row => row.OperationId == previewId, testContext.CancellationToken);
            preview.ValidateLifecycle();
            preview.OperationOrigin.Should().Be("unknown");
            preview.CapabilityPayload.Should().Be("{}");
            preview.OwnerIdAtAcceptance.Should().BeNull();
        }
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation, token, testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        await using var downgrade = new CharactersContext(fixture.Options);
        Func<Task> down = () => downgrade.GetService<IMigrator>().MigrateAsync(
            "20261202132642_CharacterEditOperationUnknownPreview", testContext.CancellationToken);
        await down.Should().ThrowAsync<Exception>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }
}
