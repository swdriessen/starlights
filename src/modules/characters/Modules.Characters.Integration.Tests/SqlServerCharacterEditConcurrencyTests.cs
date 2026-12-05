using System.Collections.Concurrent;
using System.Data.Common;
using AwesomeAssertions;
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

/// <summary>Focused SQL Server provider checks for durable Character edit operations.</summary>
[TestClass]
[DoNotParallelize] // Uses the same opt-in SQL database as the migration lifecycle checks.
public sealed class SqlServerCharacterEditConcurrencyTests(TestContext testContext)
{
    [TestMethod]
    public async Task ConcurrentSameIdPrepare_PersistsOnePreviewAndGeneratesOnce()
    {
        var connectionString = Environment.GetEnvironmentVariable("F05_US02_T03_SQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Inconclusive("Set F05_US02_T03_SQL_CONNECTION to run the isolated SQL Server provider gate.");
        }

        var interceptor = new OperationInsertObserver();
        var options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlServer(connectionString)
            .AddInterceptors(interceptor)
            .Options;
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var ownerId = Guid.NewGuid();
        var character = Character.Create(ownerId, "SQL concurrency fixture",
            new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");

        await using (var setup = new CharactersContext(options))
        {
            await setup.Database.EnsureCreatedAsync(testContext.CancellationToken);
        }

        var factory = new PooledDbContextFactory<CharactersContext>(options);
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
        var buildStore = new CharacterBuildStore(
            factory, registry, resolver, NullLogger<CharacterBuildStore>.Instance);
        await buildStore.CreateAsync(character, testContext.CancellationToken);

        var operationId = Guid.NewGuid();
        const string operationKind = "dnd-advancement-level-edit";
        const string generatedPayload = """{"preview":"single-winner"}""";
        var operation = new CharacterEditOperationRequest(
            operationId,
            operationKind,
            content,
            0,
            CharacterOperationFingerprint.Create(
                character.Id.Value, operationKind, content, 0,
                new { level = 2, method = "physical-roll", die = 5 }));
        var editStore = new CharacterEditStore(
            factory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
        var generationStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseGeneration = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var startTogether = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generationCalls = 0;

        async Task<CharacterOperationResult> PrepareAsync()
        {
            await startTogether.Task.WaitAsync(testContext.CancellationToken);
            return await editStore.PreparePreviewAsync(
                character.Id.Value,
                ownerId,
                operation,
                async cancellationToken =>
                {
                    Interlocked.Increment(ref generationCalls);
                    generationStarted.TrySetResult(true);
                    await releaseGeneration.Task.WaitAsync(cancellationToken);
                    return generatedPayload;
                },
                testContext.CancellationToken);
        }

        var firstPrepare = PrepareAsync();
        var secondPrepare = PrepareAsync();
        startTogether.TrySetResult(true);
        try
        {
            await generationStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), testContext.CancellationToken);
            await interceptor.TwoOperationInsertsObserved.WaitAsync(
                TimeSpan.FromSeconds(30), testContext.CancellationToken);
        }
        finally
        {
            releaseGeneration.TrySetResult(true);
        }

        var results = await Task.WhenAll(firstPrepare, secondPrepare)
            .WaitAsync(TimeSpan.FromSeconds(30), testContext.CancellationToken);
        results.Should().HaveCount(2);
        results[0].Should().BeEquivalentTo(results[1]);
        var preview = results[0].Should().BeOfType<CharacterPreviewOperation>().Which;
        preview.OperationId.Should().Be(operationId);
        preview.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        preview.CapabilityPayload.Should().Be(generatedPayload);
        generationCalls.Should().Be(1);

        await using var verify = new CharactersContext(options);
        var durableRows = await verify.Set<CharacterEditOperationRecord>().AsNoTracking()
            .Where(record => record.CharacterId == character.Id && record.OperationId == operationId)
            .ToListAsync(testContext.CancellationToken);
        durableRows.Should().ContainSingle();
        durableRows[0].LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        durableRows[0].CapabilityPayload.Should().Be(generatedPayload);

        var serverVersion = await verify.Database
            .SqlQueryRaw<string>("SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')) AS [Value]")
            .SingleAsync(testContext.CancellationToken);
        var databaseName = await verify.Database
            .SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]")
            .SingleAsync(testContext.CancellationToken);
        testContext.WriteLine(
            $"Provider={verify.Database.ProviderName}; SQLServerVersion={serverVersion}; Database={databaseName}");
        interceptor.ObservedConnections.Should().HaveCount(2);
        ReferenceEquals(interceptor.ObservedConnections[0], interceptor.ObservedConnections[1]).Should().BeFalse();
    }

    private sealed class OperationInsertObserver : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<DbConnection> _observedConnections = new();
        private readonly TaskCompletionSource<bool> _twoOperationInsertsObserved =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _insertCount;

        public IReadOnlyList<DbConnection> ObservedConnections => _observedConnections.ToArray();

        public Task TwoOperationInsertsObserved => _twoOperationInsertsObserved.Task;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ObserveOperationInsert(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ObserveOperationInsert(command);
            return ValueTask.FromResult(result);
        }

        private void ObserveOperationInsert(DbCommand command)
        {
            if (!command.CommandText.Contains("INSERT", StringComparison.OrdinalIgnoreCase)
                || !command.CommandText.Contains("character_edit_operations", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _observedConnections.Enqueue(command.Connection
                ?? throw new InvalidOperationException("The SQL command has no active connection."));
            if (Interlocked.Increment(ref _insertCount) == 2)
            {
                _twoOperationInsertsObserved.TrySetResult(true);
            }
        }
    }
}
