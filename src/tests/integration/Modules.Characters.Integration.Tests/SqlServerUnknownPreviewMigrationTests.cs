using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

/// <summary>Exercises both SQL Server upgrade paths for grandfathered previews.</summary>
[TestClass]
[DoNotParallelize] // Moves shared opt-in SQL databases between historical schemas.
public sealed class SqlServerUnknownPreviewMigrationTests(TestContext testContext)
{
    private const string _lifecycleMigration = "20261201071831_CharacterEditOperationLifecycleCompatibility";
    private const string _originMigration = "20261201194811_CharacterEditOperationOrigin";
    private const string _kind = "dnd-advancement-level-edit";
    private const string _payload = """{"sql":"preview"}""";
    private static readonly CharacterContentBinding _content =
        new("srd-5.2.1", "0.2.0", "srd521:character:default");

    [TestMethod]
    public async Task PreOriginPreviewRows_SurviveUpgradeAndKeepUnknownThroughLifecycle()
    {
        var options = Options("F05_US02_ORIGIN_PRE_CONNECTION");
        await using (var context = new CharactersContext(options))
        {
            await context.Database.MigrateAsync(_lifecycleMigration, testContext.CancellationToken);
        }

        var readyConfirm = await CreateFixture(options, "ready confirm");
        var readyCancel = await CreateFixture(options, "ready cancel");
        var readyRecovery = await CreateFixture(options, "ready recovery");
        var readyStale = await CreateFixture(options, "ready stale");
        var stale = await CreateFixture(options, "stale");
        var cancelled = await CreateFixture(options, "cancelled");
        var seeds = new[]
        {
            (readyConfirm, CharacterEditOperationLifecycle.PreviewReady),
            (readyCancel, CharacterEditOperationLifecycle.PreviewReady),
            (readyRecovery, CharacterEditOperationLifecycle.PreviewReady),
            (readyStale, CharacterEditOperationLifecycle.PreviewReady),
            (stale, CharacterEditOperationLifecycle.PreviewStale),
            (cancelled, CharacterEditOperationLifecycle.PreviewCancelled)
        };
        await using (var context = new CharactersContext(options))
        {
            foreach (var (fixture, state) in seeds)
            {
                await context.Database.ExecuteSqlAsync($"""
                    INSERT INTO [characters].[character_edit_operations]
                      ([character_id], [operation_id], [revision], [fingerprint], [status], [failure], [sheet],
                       [capability_payload], [capability_payload_digest], [expected_revision],
                       [fingerprint_version], [lifecycle_state], [operation_kind])
                    VALUES ({fixture.Character.Id.Value}, {fixture.Operation.OperationId}, NULL,
                      {fixture.Operation.Fingerprint}, NULL, NULL, NULL, {_payload},
                      {CharacterOperationPayload.Digest(_payload)}, 0, 2, {state}, {_kind})
                    """, testContext.CancellationToken);
            }
            await context.Database.MigrateAsync(testContext.CancellationToken);
            context.Database.HasPendingModelChanges().Should().BeFalse();
        }

        foreach (var (fixture, state) in seeds)
        {
            var row = await ReadRow(options, fixture);
            row.CharacterId.Should().Be(fixture.Character.Id);
            row.OperationId.Should().Be(fixture.Operation.OperationId);
            row.Fingerprint.Should().Be(fixture.Operation.Fingerprint);
            row.FingerprintVersion.Should().Be(2);
            row.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);
            row.OperationKind.Should().Be(_kind);
            row.ExpectedRevision.Should().Be(0);
            row.Revision.Should().BeNull();
            row.Status.Should().BeNull();
            row.Failure.Should().BeNull();
            row.Sheet.Should().BeNull();
            row.LifecycleState.Should().Be(state);
            row.CapabilityPayload.Should().Be(_payload);
            row.CapabilityPayloadDigest.Should().Be(CharacterOperationPayload.Digest(_payload));
            row.ValidateLifecycle();

            var generated = 0;
            Func<Task> retry = async () => await fixture.Store.PreparePreviewAsync(
                fixture.Character.Id.Value, fixture.OwnerId, fixture.Operation,
                _ => { generated++; return Task.FromResult(_payload); }, testContext.CancellationToken);
            await retry.Should().ThrowAsync<CharacterOperationConflictException>();
            generated.Should().Be(0);
        }

        await readyRecovery.Store.FailInterruptedAsync(testContext.CancellationToken);
        (await ReadRow(options, readyRecovery)).LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        (await ReadRow(options, stale)).LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        (await ReadRow(options, cancelled)).LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewCancelled);
        foreach (var terminal in new[] { stale, cancelled })
        {
            var before = await ReadRow(options, terminal);
            var result = await terminal.Store.CancelPreviewAsync(
                terminal.Character.Id.Value, terminal.OwnerId, terminal.Operation, testContext.CancellationToken);
            result.Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState.Should().Be(before.LifecycleState);
            (await ReadRow(options, terminal)).Should().BeEquivalentTo(before);
        }

        var cancelResult = await readyCancel.Store.CancelPreviewAsync(
            readyCancel.Character.Id.Value, readyCancel.OwnerId, readyCancel.Operation, testContext.CancellationToken);
        cancelResult.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewCancelled);
        (await ReadRow(options, readyCancel)).OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);

        var intervening = readyStale.Operation with { OperationId = Guid.NewGuid() };
        readyStale.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(intervening.OperationId, intervening.ExpectedRevision));
        (await readyStale.Store.AcceptAsync(readyStale.Character,
            intervening, testContext.CancellationToken))
            .Should().BeTrue();
        var staleResult = await readyStale.Store.ConfirmPreviewAsync(
            readyStale.Character, readyStale.OwnerId, readyStale.Operation,
            (_, _, _, _) => throw new InvalidOperationException("Stale previews must not apply."),
            testContext.CancellationToken);
        staleResult.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        var newlyStale = await ReadRow(options, readyStale);
        newlyStale.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);
        newlyStale.CapabilityPayload.Should().Be(_payload);

        var confirmResult = await readyConfirm.Store.ConfirmPreviewAsync(
            readyConfirm.Character, readyConfirm.OwnerId, readyConfirm.Operation,
            (character, _, acceptance, _) =>
            {
                character.EnsureNavigation("concept", acceptance);
                return Task.FromResult(character);
            }, testContext.CancellationToken);
        confirmResult.Should().BeOfType<CharacterAcceptedOperationReceipt>().Which.AcceptedRevision.Should().Be(1);
        var confirmed = await ReadRow(options, readyConfirm);
        confirmed.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);
        confirmed.LifecycleState.Should().Be(CharacterEditOperationLifecycle.Accepted);
        confirmed.CapabilityPayload.Should().Be(_payload);
        var generationAfterConfirm = 0;
        Func<Task> confirmedRetry = async () => await readyConfirm.Store.PreparePreviewAsync(
            readyConfirm.Character.Id.Value, readyConfirm.OwnerId, readyConfirm.Operation,
            _ => { generationAfterConfirm++; return Task.FromResult(_payload); }, testContext.CancellationToken);
        await confirmedRetry.Should().ThrowAsync<CharacterOperationConflictException>();
        generationAfterConfirm.Should().Be(0);

        var freshDirect = await CreateFixture(options, "new direct");
        freshDirect.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(freshDirect.Operation.OperationId, freshDirect.Operation.ExpectedRevision));
        (await freshDirect.Store.AcceptAsync(freshDirect.Character, freshDirect.Operation, testContext.CancellationToken))
            .Should().BeTrue();
        (await ReadRow(options, freshDirect)).OperationOrigin.Should().Be(CharacterEditOperationOrigins.Direct);
        var freshPreview = await CreateFixture(options, "new preview");
        await freshPreview.Store.PreparePreviewAsync(
            freshPreview.Character.Id.Value, freshPreview.OwnerId, freshPreview.Operation,
            _ => Task.FromResult(_payload), testContext.CancellationToken);
        (await ReadRow(options, freshPreview)).OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);

        await readyConfirm.Store.FailInterruptedAsync(testContext.CancellationToken);
        var recoveredAccepted = await ReadRow(options, readyConfirm);
        recoveredAccepted.Status.Should().Be(CharacterEditOperationStatuses.Failed);
        recoveredAccepted.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);

        await using var downgrade = new CharactersContext(options);
        Func<Task> unsafeDowngrade = () => downgrade.GetService<IMigrator>()
            .MigrateAsync(_lifecycleMigration, testContext.CancellationToken);
        await unsafeDowngrade.Should().ThrowAsync<SqlException>()
            .WithMessage("*Cannot downgrade Character operation origin while known-origin receipts exist*");
        (await ReadRow(options, freshPreview)).OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
    }

    [TestMethod]
    public async Task AppliedOriginMigration_GetsCorrectiveConstraintAndSafeDowngrade()
    {
        var options = Options("F05_US02_ORIGIN_APPLIED_CONNECTION");
        await using var context = new CharactersContext(options);
        await context.Database.MigrateAsync(_originMigration, testContext.CancellationToken);

        // Recreate the check of the originally shipped migration, without changing rows.
        await context.Database.ExecuteSqlRawAsync("""
            DECLARE @old nvarchar(max) = (SELECT [definition] FROM sys.check_constraints
                WHERE [parent_object_id] = OBJECT_ID(N'[characters].[character_edit_operations]')
                  AND [name] = N'CK_character_edit_operations_lifecycle');
            SET @old = REPLACE(@old, N'[operation_origin] IN (''unknown'', ''preview'')',
                N'[operation_origin] = ''preview''');
            IF @old LIKE N'%[[]operation_origin[]] IN (''unknown'', ''preview'')%'
                THROW 51000, 'Could not recreate the original constraint.', 1;
            ALTER TABLE [characters].[character_edit_operations]
                DROP CONSTRAINT [CK_character_edit_operations_lifecycle];
            EXEC(N'ALTER TABLE [characters].[character_edit_operations] WITH CHECK ADD CONSTRAINT '
                + N'[CK_character_edit_operations_lifecycle] CHECK ' + @old);
            """, testContext.CancellationToken);

        var fixture = await CreateFixture(options, "applied migration");
        await fixture.Store.PreparePreviewAsync(
            fixture.Character.Id.Value, fixture.OwnerId, fixture.Operation,
            _ => Task.FromResult(_payload), testContext.CancellationToken);
        var before = await ReadRow(options, fixture);
        await context.Database.MigrateAsync(testContext.CancellationToken);
        context.Database.HasPendingModelChanges().Should().BeFalse();
        var after = await ReadRow(options, fixture);
        after.Should().BeEquivalentTo(before);

        // The corrected constraint admits unknown historical states without changing known rows.
        await context.Database.ExecuteSqlAsync($"""
            UPDATE [characters].[character_edit_operations] SET [operation_origin] = 'unknown'
            WHERE [character_id] = {fixture.Character.Id.Value} AND [operation_id] = {fixture.Operation.OperationId}
            """, testContext.CancellationToken);
        var unknown = await ReadRow(options, fixture);
        unknown.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);
        unknown.ValidateLifecycle();
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(_originMigration, testContext.CancellationToken);
        (await ReadRow(options, fixture)).Should().BeEquivalentTo(unknown);
        await migrator.MigrateAsync(null, testContext.CancellationToken);
        (await ReadRow(options, fixture)).Should().BeEquivalentTo(unknown);
    }

    private static DbContextOptions<CharactersContext> Options(string variable)
    {
        var connection = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(connection))
        {
            Assert.Inconclusive($"Set {variable} to a fresh owned SQL Server database.");
        }

        return new DbContextOptionsBuilder<CharactersContext>().UseSqlServer(connection).Options;
    }

    private static async Task<Fixture> CreateFixture(DbContextOptions<CharactersContext> options, string name)
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, name, new(ruleset, _content, ruleset.Initialize(_content)));
        character.InitializeNavigation("concept");
        var factory = new PooledDbContextFactory<CharactersContext>(options);
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
        await new CharacterBuildStore(factory, registry, resolver, NullLogger<CharacterBuildStore>.Instance)
            .CreateAsync(character, CancellationToken.None);
        var store = new CharacterEditStore(factory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
        var fingerprint = CharacterOperationFingerprint.Create(character.Id.Value, _kind, _content, 0,
            new { level = 2, method = "physical-roll", die = 5 });
        return new(character, owner, new(Guid.NewGuid(), _kind, _content, 0, fingerprint), store);
    }

    private static async Task<CharacterEditOperationRecord> ReadRow(
        DbContextOptions<CharactersContext> options, Fixture fixture)
    {
        await using var context = new CharactersContext(options);
        return await context.Set<CharacterEditOperationRecord>().AsNoTracking()
            .SingleAsync(row => row.CharacterId == fixture.Character.Id
                && row.OperationId == fixture.Operation.OperationId);
    }

    private sealed record Fixture(
        Character Character, Guid OwnerId, CharacterEditOperationRequest Operation, CharacterEditStore Store);
}
