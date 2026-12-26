using System.Data.Common;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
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

/// <summary>Exercises Character edit lifecycle and failure paths against the SQL Server provider.</summary>
[TestClass]
[DoNotParallelize] // Migrates the shared opt-in SQL database and retains class-wide fixtures.
public sealed class SqlServerCharacterEditLifecycleTests(TestContext testContext)
{
    private const string _migrationBaseline = "20261128150000_AddCharacterNavigation";
    private const string _operationKind = "dnd-advancement-level-edit";
    private const string _migrationOperationFingerprint =
        "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private static readonly CharacterContentBinding _content =
        new("srd-5.2.1", "0.2.0", "srd521:character:default");

    private static LegacyFixture _legacyFixture = null!;
    private static LegacyFixture[] _legacyFixtures = [];
    private static string _connectionString = null!;

    /// <summary>Starts from the pre-lifecycle schema, seeds one legacy receipt, and applies the current migration.</summary>
    [ClassInitialize]
    public static async Task InitializeAsync(TestContext context)
    {
        _connectionString = Environment.GetEnvironmentVariable("F05_US02_T03_SQL_CONNECTION")
            ?? string.Empty;
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            Assert.Inconclusive(
                "Set F05_US02_T03_SQL_CONNECTION to the owned SQL Server LocalDB test database.");
        }

        var options = CreateOptions(_connectionString);
        await using (var baselineContext = new CharactersContext(options))
        {
            await baselineContext.Database.MigrateAsync(_migrationBaseline, context.CancellationToken);
        }

        var migrationCharacter = await CreateCharacterAsync(options, "SQL migration legacy receipt");
        _legacyFixtures =
        [
            new(migrationCharacter.Character.Id.Value, migrationCharacter.OwnerId, Guid.NewGuid(),
                _migrationOperationFingerprint, 37, CharacterEditOperationStatuses.Pending, null, null),
            new(migrationCharacter.Character.Id.Value, migrationCharacter.OwnerId, Guid.NewGuid(),
                _migrationOperationFingerprint, 38, CharacterEditOperationStatuses.Ready, null, """{"legacy":"ready"}"""),
            new(migrationCharacter.Character.Id.Value, migrationCharacter.OwnerId, Guid.NewGuid(),
                _migrationOperationFingerprint, 39, CharacterEditOperationStatuses.Failed,
                "legacy failure retained", """{"legacy":"failed"}""")
        ];
        await using (var seed = new CharactersContext(options))
        {
            foreach (var legacy in _legacyFixtures)
            {
                await seed.Database.ExecuteSqlRawAsync(
                    """
                    INSERT INTO [characters].[character_edit_operations]
                        ([character_id], [operation_id], [revision], [fingerprint], [status], [failure], [sheet])
                    VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6})
                    """,
                    [legacy.CharacterId, legacy.OperationId, legacy.Revision, legacy.Fingerprint,
                        legacy.Status, legacy.Failure, legacy.Sheet],
                    context.CancellationToken);
            }
        }

        await using (var migratedContext = new CharactersContext(options))
        {
            await migratedContext.Database.MigrateAsync(context.CancellationToken);
            var serverVersion = await migratedContext.Database
                .SqlQueryRaw<string>("SELECT @@VERSION AS [Value]")
                .SingleAsync(context.CancellationToken);
            var databaseName = await migratedContext.Database
                .SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]")
                .SingleAsync(context.CancellationToken);
            context.WriteLine(
                $"Provider={migratedContext.Database.ProviderName}; SQLServerVersion={serverVersion.Trim()}; Database={databaseName}; Migration=legacy-row forward Migrate from {_migrationBaseline} to latest.");
        }

        _legacyFixture = _legacyFixtures.Single(legacy =>
            legacy.Status == CharacterEditOperationStatuses.Failed);
    }

    /// <summary>Verifies SQL migration preservation, legacy receipt lookup, and key collision behavior.</summary>
    [TestMethod]
    public async Task LegacyReceipt_ForwardMigrationPreservesReplayAndReservesKeyOnSqlServer()
    {
        var options = CreateOptions(_connectionString);
        await using (var context = new CharactersContext(options))
        {
            foreach (var legacy in _legacyFixtures)
            {
                var row = await context.Set<CharacterEditOperationRecord>().AsNoTracking()
                    .SingleAsync(item => item.CharacterId == new CharacterId(legacy.CharacterId)
                        && item.OperationId == legacy.OperationId,
                        testContext.CancellationToken);
                row.FingerprintVersion.Should().Be(1);
                row.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);
                row.OperationKind.Should().BeNull();
                row.ExpectedRevision.Should().BeNull();
                row.LifecycleState.Should().Be(CharacterEditOperationLifecycle.Accepted);
                row.Revision.Should().Be(legacy.Revision);
                row.Fingerprint.Should().Be(legacy.Fingerprint);
                row.Status.Should().Be(legacy.Status);
                row.Failure.Should().Be(legacy.Failure);
                row.Sheet.Should().Be(legacy.Sheet);
                row.CapabilityPayload.Should().BeNull();
                row.CapabilityPayloadDigest.Should().BeNull();
            }
        }

        var factory = new PooledDbContextFactory<CharactersContext>(options);
        var editStore = CreateEditStore(factory);
        foreach (var legacy in _legacyFixtures)
        {
            var replay = await editStore.FindOperationAsync(
                legacy.CharacterId,
                legacy.OwnerId,
                legacy.OperationId,
                testContext.CancellationToken);
            replay.Should().BeOfType<CharacterLegacyOperationReceipt>();
            ((CharacterLegacyOperationReceipt)replay!).Should().BeEquivalentTo(
                new CharacterLegacyOperationReceipt(
                    legacy.OperationId,
                    legacy.Fingerprint,
                    legacy.Revision,
                    legacy.Status));
        }

        var state = await editStore.ReadAsync(
            _legacyFixture.CharacterId, _legacyFixture.OwnerId, testContext.CancellationToken);
        state.Should().NotBeNull();
        var operation = CreateOperation(
            state!.Character, _content, 0, _legacyFixture.OperationId, _operationKind, new { level = 2 });
        var generationCalls = 0;
        Func<Task> newRouteCollision = async () =>
        {
            await editStore.PreparePreviewAsync(
                _legacyFixture.CharacterId,
                _legacyFixture.OwnerId,
                operation,
                _ =>
                {
                    Interlocked.Increment(ref generationCalls);
                    return Task.FromResult("""{"mustNotGenerate":true}""");
                },
                testContext.CancellationToken);
        };
        await newRouteCollision.Should().ThrowAsync<CharacterOperationConflictException>();
        generationCalls.Should().Be(0);

        state.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision));
        (await editStore.AcceptAsync(state.Character, operation, testContext.CancellationToken))
            .Should().BeFalse();
        var afterCollision = await editStore.ReadAsync(
            _legacyFixture.CharacterId, _legacyFixture.OwnerId, testContext.CancellationToken);
        afterCollision!.Revision.Should().Be(0);
    }

    /// <summary>Verifies provider arbitration when prepare and direct acceptance reuse operation keys.</summary>
    [TestMethod]
    public async Task PrepareAndDirectAccept_CollidingKeysAreArbitratedWithoutPartialCharacterMutation()
    {
        var previewFixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL preview collision");
        var previewOperation = CreateOperation(previewFixture.Character, _content, 0);
        var preview = await previewFixture.EditStore.PreparePreviewAsync(
            previewFixture.Character.Id.Value,
            previewFixture.OwnerId,
            previewOperation,
            _ => Task.FromResult("""{"reserved":"preview"}"""),
            testContext.CancellationToken);
        preview.Should().BeOfType<CharacterPreviewOperation>();

        previewFixture.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(previewOperation.OperationId, previewOperation.ExpectedRevision));
        var collidingDirectWrite = await previewFixture.EditStore.AcceptAsync(
            previewFixture.Character, previewOperation, testContext.CancellationToken);
        collidingDirectWrite.Should().BeFalse();
        await AssertBuildRevisionAsync(previewFixture, 0);
        (await ReadOperationAsync(previewFixture, previewOperation.OperationId))
            .LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);

        var acceptedFixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL accepted collision");
        var directOperation = CreateOperation(
            acceptedFixture.Character, _content, 0, operationKind: _operationKind);
        acceptedFixture.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(directOperation.OperationId, directOperation.ExpectedRevision));
        (await acceptedFixture.EditStore.AcceptAsync(
            acceptedFixture.Character, directOperation, testContext.CancellationToken)).Should().BeTrue();

        var generationCalls = 0;
        Func<Task> prepareCollision = async () =>
        {
            await acceptedFixture.EditStore.PreparePreviewAsync(
                acceptedFixture.Character.Id.Value,
                acceptedFixture.OwnerId,
                directOperation,
                _ =>
                {
                    Interlocked.Increment(ref generationCalls);
                    return Task.FromResult("""{"mustNotGenerate":true}""");
                },
                testContext.CancellationToken);
        };
        await prepareCollision.Should().ThrowAsync<CharacterOperationConflictException>();
        generationCalls.Should().Be(0);
        await AssertBuildRevisionAsync(acceptedFixture, 1);
        (await ReadOperationAsync(acceptedFixture, directOperation.OperationId))
            .OperationOrigin.Should().Be(CharacterEditOperationOrigins.Direct);
    }

    /// <summary>Verifies confirmation and cancellation commit one terminal state with idempotent retries.</summary>
    [TestMethod]
    public async Task ConfirmationAndCancellation_ConditionallyCommitOneTerminalStateAndReplayIt()
    {
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL confirm cancel race");
        var operation = CreateOperation(fixture.Character, _content, 0);
        await PrepareAsync(fixture, operation);
        var startsTogether = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var applyCalls = 0;

        async Task<CharacterOperationResult> ConfirmAsync()
        {
            await startsTogether.Task.WaitAsync(testContext.CancellationToken);
            return await fixture.EditStore.ConfirmPreviewAsync(
                fixture.Character,
                fixture.OwnerId,
                operation,
                (character, _, acceptance, _) =>
                {
                    character.EnsureNavigation("concept", acceptance);
                    Interlocked.Increment(ref applyCalls);
                    return Task.FromResult(character);
                },
                testContext.CancellationToken);
        }

        async Task<CharacterOperationResult> CancelAsync()
        {
            await startsTogether.Task.WaitAsync(testContext.CancellationToken);
            return await fixture.EditStore.CancelPreviewAsync(
                fixture.Character.Id.Value, fixture.OwnerId, operation, testContext.CancellationToken);
        }

        var confirmation = ConfirmAsync();
        var cancellation = CancelAsync();
        startsTogether.TrySetResult(true);
        var results = await Task.WhenAll(confirmation, cancellation)
            .WaitAsync(TimeSpan.FromSeconds(30), testContext.CancellationToken);
        var terminal = results[0];
        results[1].Should().BeEquivalentTo(terminal);
        (await ReadOperationAsync(fixture, operation.OperationId))
            .OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
        (terminal is CharacterAcceptedOperationReceipt
            or CharacterPreviewOperation { LifecycleState: CharacterEditOperationLifecycle.PreviewCancelled })
            .Should().BeTrue();

        if (terminal is CharacterAcceptedOperationReceipt)
        {
            applyCalls.Should().Be(1);
            (await fixture.EditStore.ConfirmPreviewAsync(
                fixture.Character,
                fixture.OwnerId,
                operation,
                (_, _, _, _) => throw new InvalidOperationException("Accepted replay must not apply twice."),
                testContext.CancellationToken)).Should().BeEquivalentTo(terminal);
            (await fixture.EditStore.CancelPreviewAsync(
                fixture.Character.Id.Value, fixture.OwnerId, operation, testContext.CancellationToken))
                .Should().BeEquivalentTo(terminal);
            await AssertBuildRevisionAsync(fixture, 1);
        }
        else
        {
            // A cancellation can win after the prepared edit has been applied to the
            // in-memory Character but before its conditional database commit.
            (applyCalls <= 1).Should().BeTrue();
            (await fixture.EditStore.CancelPreviewAsync(
                fixture.Character.Id.Value, fixture.OwnerId, operation, testContext.CancellationToken))
                .Should().BeEquivalentTo(terminal);
            (await fixture.EditStore.ConfirmPreviewAsync(
                fixture.Character,
                fixture.OwnerId,
                operation,
                (_, _, _, _) => throw new InvalidOperationException("Cancelled preview must not apply."),
                testContext.CancellationToken)).Should().BeEquivalentTo(terminal);
            await AssertBuildRevisionAsync(fixture, 0);
        }

        (await ReadOperationAsync(fixture, operation.OperationId)).LifecycleState.Should().Be(
            terminal is CharacterAcceptedOperationReceipt
                ? CharacterEditOperationLifecycle.Accepted
                : CharacterEditOperationLifecycle.PreviewCancelled);
    }

    /// <summary>Verifies two different previews at one revision cannot both commit that accepted revision.</summary>
    [TestMethod]
    public async Task DifferentPreviewsConfirmedAtSameRevision_OneWinsAndOtherBecomesStale()
    {
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL revision race");
        var firstOperation = CreateOperation(
            fixture.Character, _content, 0, intent: new { level = 2, method = "physical-roll", die = 5 });
        var secondOperation = CreateOperation(
            fixture.Character, _content, 0, intent: new { level = 2, method = "physical-roll", die = 6 });
        await PrepareAsync(fixture, firstOperation);
        await PrepareAsync(fixture, secondOperation);

        var firstApplyStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondApplyStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstApply = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var applyCalls = 0;
        var secondCharacter = (await fixture.EditStore.ReadAsync(
            fixture.Character.Id.Value, fixture.OwnerId, testContext.CancellationToken))!.Character;

        var firstConfirmation = fixture.EditStore.ConfirmPreviewAsync(
            fixture.Character,
            fixture.OwnerId,
            firstOperation,
            async (character, _, acceptance, cancellationToken) =>
            {
                character.EnsureNavigation("concept", acceptance);
                Interlocked.Increment(ref applyCalls);
                firstApplyStarted.TrySetResult(true);
                await releaseFirstApply.Task.WaitAsync(cancellationToken);
                return character;
            },
            testContext.CancellationToken);
        await firstApplyStarted.Task.WaitAsync(TimeSpan.FromSeconds(15), testContext.CancellationToken);

        var secondConfirmation = fixture.EditStore.ConfirmPreviewAsync(
            secondCharacter,
            fixture.OwnerId,
            secondOperation,
            (character, _, acceptance, _) =>
            {
                character.EnsureNavigation("concept", acceptance);
                Interlocked.Increment(ref applyCalls);
                secondApplyStarted.TrySetResult(true);
                return Task.FromResult(character);
            },
            testContext.CancellationToken);

        try
        {
            await secondApplyStarted.Task.WaitAsync(TimeSpan.FromSeconds(15), testContext.CancellationToken);
        }
        finally
        {
            releaseFirstApply.TrySetResult(true);
        }

        var outcomes = await Task.WhenAll(firstConfirmation, secondConfirmation)
            .WaitAsync(TimeSpan.FromSeconds(30), testContext.CancellationToken);
        var accepted = outcomes.OfType<CharacterAcceptedOperationReceipt>().Should().ContainSingle().Which;
        var stale = outcomes.OfType<CharacterPreviewOperation>().Should().ContainSingle().Which;
        accepted.AcceptedRevision.Should().Be(1);
        stale.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        applyCalls.Should().Be(2);
        await AssertBuildRevisionAsync(fixture, 1);

        var acceptedRow = await ReadOperationAsync(fixture, accepted.OperationId);
        acceptedRow.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
        acceptedRow.LifecycleState.Should().Be(CharacterEditOperationLifecycle.Accepted);
        acceptedRow.Revision.Should().Be(1);
        acceptedRow.Status.Should().Be(CharacterEditOperationStatuses.Pending);
        var staleRow = await ReadOperationAsync(fixture, stale.OperationId);
        staleRow.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
        staleRow.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        staleRow.Revision.Should().BeNull();
        staleRow.Status.Should().BeNull();
    }

    /// <summary>Verifies generation and apply failures roll back without partial facts or accepted receipts.</summary>
    [TestMethod]
    public async Task GenerationAndApplyFailures_RollBackWithoutPartialCharacterOrReceipt()
    {
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL rollback failures");
        var generationOperation = CreateOperation(fixture.Character, _content, 0);
        Func<Task> generationFailure = async () =>
        {
            await fixture.EditStore.PreparePreviewAsync(
                fixture.Character.Id.Value,
                fixture.OwnerId,
                generationOperation,
                _ => throw new InvalidOperationException("injected SQL generation failure"),
                testContext.CancellationToken);
        };
        await generationFailure.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("injected SQL generation failure");
        await AssertBuildRevisionAsync(fixture, 0);
        (await ReadOperationAsync(fixture, generationOperation.OperationId, allowMissing: true)).Should().BeNull();

        await PrepareAsync(fixture, generationOperation);
        var applyFailure = () => fixture.EditStore.ConfirmPreviewAsync(
            fixture.Character,
            fixture.OwnerId,
            generationOperation,
            (_, _, _, _) => throw new InvalidOperationException("injected SQL apply failure"),
            testContext.CancellationToken);
        await applyFailure.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("injected SQL apply failure");
        await AssertBuildRevisionAsync(fixture, 0);
        (await ReadOperationAsync(fixture, generationOperation.OperationId))
            .LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);

        var retried = await fixture.EditStore.ConfirmPreviewAsync(
            fixture.Character,
            fixture.OwnerId,
            generationOperation,
            (character, _, acceptance, _) =>
            {
                character.EnsureNavigation("concept", acceptance);
                return Task.FromResult(character);
            },
            testContext.CancellationToken);
        retried.Should().BeOfType<CharacterAcceptedOperationReceipt>()
            .Which.AcceptedRevision.Should().Be(1);
        await AssertBuildRevisionAsync(fixture, 1);
        (await ReadOperationAsync(fixture, generationOperation.OperationId))
            .LifecycleState.Should().Be(CharacterEditOperationLifecycle.Accepted);
    }

    /// <summary>Verifies a SQL command timeout leaves no reservation and permits same-key retry.</summary>
    [TestMethod]
    public async Task SqlCommandTimeout_DoesNotLeaveReservationOrChangeCharacter()
    {
        var observer = new BuildReadObserver();
        var options = CreateOptions(_connectionString, observer, commandTimeoutSeconds: 1);
        var fixture = await CreateCharacterAsync(options, "SQL timeout");
        var operation = CreateOperation(fixture.Character, _content, 0);

        await using var blocker = new CharactersContext(CreateOptions(_connectionString));
        await using var transaction = await blocker.Database.BeginTransactionAsync(testContext.CancellationToken);
        await blocker.Database.ExecuteSqlAsync(
            $"UPDATE [characters].[character_build] SET [revision] = [revision] WHERE [character_id] = {fixture.Character.Id.Value}",
            testContext.CancellationToken);

        var preparing = fixture.EditStore.PreparePreviewAsync(
            fixture.Character.Id.Value,
            fixture.OwnerId,
            operation,
            _ => Task.FromResult("""{"afterTimeout":"must-not-commit"}"""),
            testContext.CancellationToken);
        await observer.BuildReadStarted.WaitAsync(TimeSpan.FromSeconds(15), testContext.CancellationToken);
        try
        {
            await preparing.WaitAsync(TimeSpan.FromSeconds(15), testContext.CancellationToken);
            Assert.Fail("Expected a SQL command timeout.");
        }
        catch (SqlException exception)
        {
            // The locked build read can time out before the insert.
            exception.Number.Should().Be(-2);
        }
        catch (DbUpdateException exception)
        {
            // If the read succeeds, EF wraps a timeout during the receipt insert.
            exception.InnerException.Should().BeOfType<SqlException>().Which.Number.Should().Be(-2);
        }
        await transaction.RollbackAsync(testContext.CancellationToken);

        await AssertBuildRevisionAsync(fixture, 0);
        (await ReadOperationAsync(fixture, operation.OperationId, allowMissing: true)).Should().BeNull();
        var retry = await PrepareAsync(fixture, operation);
        retry.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        (await ReadOperationAsync(fixture, operation.OperationId))
            .LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
    }

    /// <summary>Verifies retry resolves a committed acceptance after its acknowledgement is lost.</summary>
    [TestMethod]
    public async Task LostCommitAcknowledgement_RetryFindsAcceptedReceiptWithoutApplyingTwice()
    {
        var interceptor = new LostCommitAcknowledgementInterceptor();
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString, interceptor), "SQL lost acknowledgement");
        var operation = CreateOperation(fixture.Character, _content, 0);
        await PrepareAsync(fixture, operation);
        var applyCalls = 0;

        interceptor.Arm();
        Func<Task> lostResponse = async () =>
        {
            await fixture.EditStore.ConfirmPreviewAsync(
                fixture.Character,
                fixture.OwnerId,
                operation,
                (character, _, acceptance, _) =>
                {
                    character.EnsureNavigation("concept", acceptance);
                    Interlocked.Increment(ref applyCalls);
                    return Task.FromResult(character);
                },
                testContext.CancellationToken);
        };
        await lostResponse.Should().ThrowAsync<IOException>()
            .WithMessage(LostCommitAcknowledgementInterceptor.InjectedMessage);

        var reconstructedStore = CreateEditStore(fixture.Factory);
        var retry = await reconstructedStore.ConfirmPreviewAsync(
            fixture.Character,
            fixture.OwnerId,
            operation,
            (_, _, _, _) => throw new InvalidOperationException("Unknown-commit retry must not reapply."),
            testContext.CancellationToken);
        retry.Should().BeOfType<CharacterAcceptedOperationReceipt>()
            .Which.AcceptedRevision.Should().Be(1);
        var prepareRetry = await reconstructedStore.PreparePreviewAsync(
            fixture.Character.Id.Value,
            fixture.OwnerId,
            operation,
            _ => throw new InvalidOperationException("Accepted preview retry must not generate again."),
            testContext.CancellationToken);
        prepareRetry.Should().BeOfType<CharacterAcceptedOperationReceipt>()
            .Which.AcceptedRevision.Should().Be(1);
        applyCalls.Should().Be(1);
        await AssertBuildRevisionAsync(fixture, 1);
        var row = await ReadOperationAsync(fixture, operation.OperationId);
        row.LifecycleState.Should().Be(CharacterEditOperationLifecycle.Accepted);
        row.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
        row.Revision.Should().Be(1);
    }

    /// <summary>Verifies reconstructed stores preserve previews while recovery separately fails accepted and build work.</summary>
    [TestMethod]
    public async Task ReconstructedStoreAndRestartRecovery_PreservePreviewAndSeparateAcceptedAndBuildRecovery()
    {
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL recovery");
        var acceptedOperation = CreateOperation(fixture.Character, _content, 0, intent: new { level = 2 });
        fixture.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(acceptedOperation.OperationId, acceptedOperation.ExpectedRevision));
        (await fixture.EditStore.AcceptAsync(
            fixture.Character, acceptedOperation, testContext.CancellationToken)).Should().BeTrue();

        var previewOperation = CreateOperation(
            fixture.Character, _content, 1, intent: new { level = 3, die = 5 });
        await PrepareAsync(fixture, previewOperation);

        var previewBeforeRestart = await ReadOperationAsync(fixture, previewOperation.OperationId);
        previewBeforeRestart.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        var reconstructedStore = CreateEditStore(fixture.Factory);
        (await reconstructedStore.FindOperationAsync(
            fixture.Character.Id.Value,
            fixture.OwnerId,
            previewOperation.OperationId,
            testContext.CancellationToken))
            .Should().BeOfType<CharacterPreviewOperation>()
            .Which.CapabilityPayload.Should().Be(previewBeforeRestart.CapabilityPayload);

        var buildOnly = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL build-only recovery");
        await using (var context = new CharactersContext(fixture.Options))
        {
            await context.Set<CharacterBuildRecord>()
                .Where(record => record.CharacterId == buildOnly.Character.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(record => record.Status, CharacterEditOperationStatuses.Pending)
                    .SetProperty(record => record.Sheet, (string?)"""{"old":"sheet"}""")
                    .SetProperty(record => record.SheetRevision, (long?)0),
                    testContext.CancellationToken);
        }

        await reconstructedStore.FailInterruptedAsync(testContext.CancellationToken);

        var acceptedRow = await ReadOperationAsync(fixture, acceptedOperation.OperationId);
        acceptedRow.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Direct);
        acceptedRow.LifecycleState.Should().Be(CharacterEditOperationLifecycle.Accepted);
        acceptedRow.Status.Should().Be(CharacterEditOperationStatuses.Failed);
        acceptedRow.Failure.Should().NotBeNullOrWhiteSpace();
        var survivingPreview = await ReadOperationAsync(fixture, previewOperation.OperationId);
        survivingPreview.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
        survivingPreview.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        survivingPreview.Status.Should().BeNull();
        survivingPreview.Revision.Should().BeNull();

        await using var verify = new CharactersContext(fixture.Options);
        var recoveredBuildOnly = await verify.Set<CharacterBuildRecord>().AsNoTracking()
            .SingleAsync(record => record.CharacterId == buildOnly.Character.Id, testContext.CancellationToken);
        recoveredBuildOnly.Status.Should().Be(CharacterEditOperationStatuses.Failed);
        recoveredBuildOnly.Failure.Should().NotBeNullOrWhiteSpace();
        recoveredBuildOnly.Sheet.Should().BeNull();
        recoveredBuildOnly.SheetRevision.Should().BeNull();
    }

    /// <summary>Verifies a late accepted revision completion cannot overwrite a newer SQL Server build.</summary>
    [TestMethod]
    public async Task LateAcceptedCompletion_DoesNotPublishOverNewerBuildOrPreview()
    {
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL late completion");
        var firstOperation = CreateOperation(fixture.Character, _content, 0, intent: new { level = 2 });
        fixture.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(firstOperation.OperationId, firstOperation.ExpectedRevision));
        (await fixture.EditStore.AcceptAsync(
            fixture.Character, firstOperation, testContext.CancellationToken)).Should().BeTrue();

        var afterFirst = await fixture.EditStore.ReadAsync(
            fixture.Character.Id.Value, fixture.OwnerId, testContext.CancellationToken);
        afterFirst.Should().NotBeNull();
        var secondOperation = CreateOperation(
            afterFirst!.Character, _content, afterFirst.Revision, intent: new { level = 3 });
        afterFirst.Character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(secondOperation.OperationId, secondOperation.ExpectedRevision));
        (await fixture.EditStore.AcceptAsync(
            afterFirst.Character, secondOperation, testContext.CancellationToken)).Should().BeTrue();

        var afterSecond = await fixture.EditStore.ReadAsync(
            fixture.Character.Id.Value, fixture.OwnerId, testContext.CancellationToken);
        afterSecond.Should().NotBeNull();
        var previewOperation = CreateOperation(
            afterSecond!.Character, _content, afterSecond.Revision, intent: new { level = 4, die = 5 });
        await PrepareAsync(fixture, previewOperation);

        await fixture.EditStore.CompleteAsync(
            fixture.Character.Id.Value,
            firstOperation.ExpectedRevision + 1,
            firstOperation.OperationId,
            """{"oldRevision":"sheet"}""",
            null,
            testContext.CancellationToken);

        var currentBuild = await ReadBuildAsync(fixture);
        currentBuild.Revision.Should().Be(2);
        currentBuild.OperationId.Should().Be(secondOperation.OperationId);
        currentBuild.Status.Should().Be(CharacterEditOperationStatuses.Pending);
        currentBuild.Sheet.Should().BeNull();
        currentBuild.SheetRevision.Should().BeNull();

        var completedOldOperation = await ReadOperationAsync(fixture, firstOperation.OperationId);
        completedOldOperation.Status.Should().Be(CharacterEditOperationStatuses.Ready);
        completedOldOperation.Sheet.Should().Be("""{"oldRevision":"sheet"}""");
        completedOldOperation.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Direct);
        var survivingPreview = await ReadOperationAsync(fixture, previewOperation.OperationId);
        survivingPreview.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        survivingPreview.Status.Should().BeNull();
        survivingPreview.Revision.Should().BeNull();
        survivingPreview.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
    }

    /// <summary>Verifies unauthorized and stale-pin commands leave Character facts unchanged.</summary>
    [TestMethod]
    public async Task OwnerAndChangedPinChecks_DoNotMutateCharacterAndPersistOnlyStalePreview()
    {
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL owner pin stale");
        var operation = CreateOperation(fixture.Character, _content, 0);
        await PrepareAsync(fixture, operation);

        (await fixture.EditStore.FindOperationAsync(
            fixture.Character.Id.Value, Guid.NewGuid(), operation.OperationId, testContext.CancellationToken))
            .Should().BeNull();
        Func<Task> unauthorizedCancel = () => fixture.EditStore.CancelPreviewAsync(
            fixture.Character.Id.Value, Guid.NewGuid(), operation, testContext.CancellationToken);
        await unauthorizedCancel.Should().ThrowAsync<CharacterOperationConflictException>();

        var before = await ReadBuildAsync(fixture);
        await using (var mutatePin = new CharactersContext(fixture.Options))
        {
            await mutatePin.Set<CharacterBuildRecord>()
                .Where(record => record.CharacterId == fixture.Character.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(record => record.PackVersion, "0.2.1"),
                    testContext.CancellationToken);
        }

        var applyCalls = 0;
        var stale = await fixture.EditStore.ConfirmPreviewAsync(
            fixture.Character,
            fixture.OwnerId,
            operation,
            (character, _, _, _) =>
            {
                Interlocked.Increment(ref applyCalls);
                return Task.FromResult(character);
            },
            testContext.CancellationToken);
        stale.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        applyCalls.Should().Be(0);
        var after = await ReadBuildAsync(fixture);
        after.Revision.Should().Be(before.Revision);
        after.Composition.Should().Be(before.Composition);
        after.PackId.Should().Be(before.PackId);
        after.PackVersion.Should().Be("0.2.1");
        after.CharacterElementId.Should().Be(before.CharacterElementId);

        var staleRow = await ReadOperationAsync(fixture, operation.OperationId);
        staleRow.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
        staleRow.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        staleRow.Revision.Should().BeNull();
        staleRow.Status.Should().BeNull();
    }

    /// <summary>Verifies SQL constraints and store validation reject a corrupt lifecycle state.</summary>
    [TestMethod]
    public async Task CorruptLifecycleState_IsRejectedBySqlConstraintAndByStoreValidation()
    {
        var fixture = await CreateCharacterAsync(CreateOptions(_connectionString), "SQL corrupt lifecycle");
        var operation = CreateOperation(fixture.Character, _content, 0);
        await PrepareAsync(fixture, operation);

        Func<Task> sqlConstraint = async () =>
        {
            await using var context = new CharactersContext(fixture.Options);
            await context.Database.ExecuteSqlAsync(
                $"UPDATE [characters].[character_edit_operations] SET [lifecycle_state] = {"Preparing"} WHERE [character_id] = {fixture.Character.Id.Value} AND [operation_id] = {operation.OperationId}",
                testContext.CancellationToken);
        };
        (await sqlConstraint.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);

        await using (var bypassConstraint = new CharactersContext(fixture.Options))
        {
            await bypassConstraint.Database.ExecuteSqlRawAsync(
                """
                ALTER TABLE [characters].[character_edit_operations]
                    NOCHECK CONSTRAINT [CK_character_edit_operations_lifecycle];
                """,
                testContext.CancellationToken);
            await bypassConstraint.Database.ExecuteSqlAsync(
                $"UPDATE [characters].[character_edit_operations] SET [lifecycle_state] = {"Preparing"} WHERE [character_id] = {fixture.Character.Id.Value} AND [operation_id] = {operation.OperationId}",
                testContext.CancellationToken);
        }

        Func<Task> invalidState = async () =>
        {
            await fixture.EditStore.FindOperationAsync(
                fixture.Character.Id.Value,
                fixture.OwnerId,
                operation.OperationId,
                testContext.CancellationToken);
        };
        await invalidState.Should().ThrowAsync<InvalidCharacterStateException>();

        await using (var restoreConstraint = new CharactersContext(fixture.Options))
        {
            await restoreConstraint.Database.ExecuteSqlAsync(
                $"UPDATE [characters].[character_edit_operations] SET [lifecycle_state] = {CharacterEditOperationLifecycle.PreviewReady} WHERE [character_id] = {fixture.Character.Id.Value} AND [operation_id] = {operation.OperationId}",
                testContext.CancellationToken);
            await restoreConstraint.Database.ExecuteSqlRawAsync(
                """
                ALTER TABLE [characters].[character_edit_operations]
                    WITH CHECK CHECK CONSTRAINT [CK_character_edit_operations_lifecycle];
                """,
                testContext.CancellationToken);
        }

        (await ReadOperationAsync(fixture, operation.OperationId))
            .LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
    }

    private async Task<CharacterOperationResult> PrepareAsync(
        CharacterFixture fixture,
        CharacterEditOperationRequest operation,
        string payload = """{"sql":"preview"}""")
    {
        return await fixture.EditStore.PreparePreviewAsync(
                fixture.Character.Id.Value,
                fixture.OwnerId,
                operation,
                _ => Task.FromResult(payload),
                testContext.CancellationToken);
    }

    private static async Task<CharacterFixture> CreateCharacterAsync(
        DbContextOptions<CharactersContext> options,
        string name)
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var ownerId = Guid.NewGuid();
        var character = Character.Create(
            ownerId, name, new(ruleset, _content, ruleset.Initialize(_content)));
        character.InitializeNavigation("concept");
        var factory = new PooledDbContextFactory<CharactersContext>(options);
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
        var buildStore = new CharacterBuildStore(
            factory, registry, resolver, NullLogger<CharacterBuildStore>.Instance);
        await buildStore.CreateAsync(character, CancellationToken.None);
        var editStore = new CharacterEditStore(
            factory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
        return new(character, ownerId, _content, options, factory, editStore);
    }

    private static CharacterEditStore CreateEditStore(IDbContextFactory<CharactersContext> factory)
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
        return new(factory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
    }

    private static CharacterEditOperationRequest CreateOperation(
        Character character,
        CharacterContentBinding content,
        long expectedRevision,
        Guid? operationId = null,
        string operationKind = _operationKind,
        object? intent = null)
    {
        var actualIntent = intent ?? new { level = 2, method = "physical-roll", die = 5 };
        var fingerprint = CharacterOperationFingerprint.Create(
            character.Id.Value, operationKind, content, expectedRevision, actualIntent);
        return new(operationId ?? Guid.NewGuid(), operationKind, content, expectedRevision, fingerprint);
    }

    private static DbContextOptions<CharactersContext> CreateOptions(
        string connectionString,
        params IInterceptor[] interceptors)
    {
        return CreateOptions(connectionString, commandTimeoutSeconds: null, interceptors);
    }

    private static DbContextOptions<CharactersContext> CreateOptions(
        string connectionString,
        IInterceptor interceptor,
        int commandTimeoutSeconds)
    {
        return CreateOptions(connectionString, commandTimeoutSeconds, interceptor);
    }

    private static DbContextOptions<CharactersContext> CreateOptions(
        string connectionString,
        int? commandTimeoutSeconds,
        params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlServer(connectionString, sql =>
            {
                if (commandTimeoutSeconds.HasValue)
                {
                    sql.CommandTimeout(commandTimeoutSeconds.Value);
                }
            });
        if (interceptors.Length > 0)
        {
            builder.AddInterceptors(interceptors);
        }

        return builder.Options;
    }

    private static async Task<CharacterEditOperationRecord> ReadOperationAsync(
        CharacterFixture fixture,
        Guid operationId,
        bool allowMissing = false)
    {
        await using var context = new CharactersContext(fixture.Options);
        var query = context.Set<CharacterEditOperationRecord>().AsNoTracking()
            .Where(item => item.CharacterId == fixture.Character.Id && item.OperationId == operationId);
        var record = await query.SingleOrDefaultAsync();
        if (record is null && !allowMissing)
        {
            throw new InvalidOperationException($"SQL operation row {operationId} was not found.");
        }

        return record!;
    }

    private static async Task<CharacterBuildRecord> ReadBuildAsync(CharacterFixture fixture)
    {
        await using var context = new CharactersContext(fixture.Options);
        return await context.Set<CharacterBuildRecord>().AsNoTracking()
            .SingleAsync(record => record.CharacterId == fixture.Character.Id);
    }

    private static async Task AssertBuildRevisionAsync(CharacterFixture fixture, long expectedRevision)
    {
        (await ReadBuildAsync(fixture)).Revision.Should().Be(expectedRevision);
    }

    private sealed record CharacterFixture(
        Character Character,
        Guid OwnerId,
        CharacterContentBinding Content,
        DbContextOptions<CharactersContext> Options,
        IDbContextFactory<CharactersContext> Factory,
        CharacterEditStore EditStore);

    private sealed record LegacyFixture(
        Guid CharacterId,
        Guid OwnerId,
        Guid OperationId,
        string Fingerprint,
        long Revision,
        string Status,
        string? Failure,
        string? Sheet);

    private sealed class BuildReadObserver : DbCommandInterceptor
    {
        private readonly TaskCompletionSource<bool> _buildReadStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task BuildReadStarted => _buildReadStarted.Task;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("character_build", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                _buildReadStarted.TrySetResult(true);
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class LostCommitAcknowledgementInterceptor : DbTransactionInterceptor
    {
        public const string InjectedMessage = "Injected lost SQL commit acknowledgement.";
        private int _armed;

        public void Arm()
        {
            Interlocked.Exchange(ref _armed, 1);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 1)
            {
                throw new IOException(InjectedMessage);
            }

            return Task.CompletedTask;
        }
    }
}
