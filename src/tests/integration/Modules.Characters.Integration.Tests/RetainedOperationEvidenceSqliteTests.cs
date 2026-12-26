using System.Data.Common;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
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
using Starlights.RuleSets.DND5E5.Rules;

namespace Modules.Characters.Integration.Tests;

/// <summary>Exercises the persistence retention boundary independently of Ruleset evidence semantics.</summary>
[TestClass]
public sealed class RetainedOperationEvidenceSqliteTests(TestContext testContext)
{
    [TestMethod]
    public async Task AmbiguousPreviewCommit_AndFailedLookup_ReturnUnknownWithoutRegeneration()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(testContext.CancellationToken);
        var options = new DbContextOptionsBuilder<CharactersContext>().UseSqlite(connection).Options;
        await using (var setup = new CharactersContext(options))
        {
            await setup.Database.EnsureCreatedAsync(testContext.CancellationToken);
        }
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "ambiguous preview",
            new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
        var normalFactory = new PooledDbContextFactory<CharactersContext>(options);
        await new CharacterBuildStore(normalFactory, registry, resolver, NullLogger<CharacterBuildStore>.Instance)
            .CreateAsync(character, testContext.CancellationToken);
        var faultFactory = new AmbiguousPreviewFactory(options);
        var store = new CharacterEditStore(faultFactory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
        const string kind = "test-ambiguous-preview";
        var operation = new CharacterEditOperationRequest(Guid.NewGuid(), kind, content, 0,
            CharacterOperationFingerprint.Create(character.Id.Value, kind, content, 0, new { level = 2 }));
        var generated = 0;
        Func<Task> prepare = async () => await store.PreparePreviewAsync(character.Id.Value, owner, operation,
            _ => { generated++; return Task.FromResult("{}"); }, testContext.CancellationToken);
        var unknown = (await prepare.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>()).Which;
        var failures = unknown.InnerException.Should().BeOfType<AggregateException>().Which.InnerExceptions;
        failures.Should().ContainSingle(exception => exception.Message == "lost preview commit response");
        failures.Should().ContainSingle(exception => exception.Message == "receipt lookup unavailable");
        generated.Should().Be(1);

        var retry = new CharacterEditStore(normalFactory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
        var result = await retry.PreparePreviewAsync(character.Id.Value, owner, operation,
            _ => { generated++; return Task.FromResult("{}"); }, testContext.CancellationToken);
        result.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        generated.Should().Be(1);
    }

    [TestMethod]
    public async Task RetainedRow_RejectsStandaloneBuildDeletionAndProvenanceChanges()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(testContext.CancellationToken);
        var options = new DbContextOptionsBuilder<CharactersContext>().UseSqlite(connection).Options;
        await using (var setup = new CharactersContext(options))
        {
            await setup.Database.EnsureCreatedAsync(testContext.CancellationToken);
        }

        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "retention boundary",
            new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        var factory = new PooledDbContextFactory<CharactersContext>(options);
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
        await new CharacterBuildStore(factory, registry, resolver, NullLogger<CharacterBuildStore>.Instance)
            .CreateAsync(character, testContext.CancellationToken);
        var store = new CharacterEditStore(factory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
        const string kind = "test-retained-evidence";
        var operation = new CharacterEditOperationRequest(Guid.NewGuid(), kind, content, 0,
            CharacterOperationFingerprint.Create(character.Id.Value, kind, content, 0, new { level = 2 }));
        await store.PreparePreviewAsync(character.Id.Value, owner, operation,
            _ => Task.FromResult("{}"), testContext.CancellationToken);

        // Emulate the approved atomic confirmation's accepted row and revision CAS.
        // This is a persistence guard fixture, not evidence that the payload is a valid gain.
        await using (var seed = new CharactersContext(options))
        {
            await using var transaction = await seed.Database.BeginTransactionAsync(testContext.CancellationToken);
            await seed.Set<CharacterBuildRecord>().Where(item => item.CharacterId == character.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Revision, 1),
                    testContext.CancellationToken);
            await seed.Set<CharacterEditOperationRecord>().Where(item => item.OperationId == operation.OperationId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.LifecycleState, CharacterEditOperationLifecycle.Accepted)
                    .SetProperty(item => item.Revision, 1)
                    .SetProperty(item => item.Status, CharacterEditOperationStatuses.Pending)
                    .SetProperty(item => item.RetainedAsEvidence, true), testContext.CancellationToken);
            await transaction.CommitAsync(testContext.CancellationToken);
        }

        foreach (var synchronous in new[] { true, false })
        {
            await using var context = new CharactersContext(options);
            var build = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            context.Remove(build);
            context.ChangeTracker.Entries<CharacterEditOperationRecord>().Should().BeEmpty();
            if (synchronous)
            {
                Action delete = () => context.SaveChanges();
                delete.Should().Throw<InvalidOperationException>();
            }
            else
            {
                Func<Task> delete = () => context.SaveChangesAsync(testContext.CancellationToken);
                await delete.Should().ThrowAsync<InvalidOperationException>();
            }
        }

        await using (var change = new CharactersContext(options))
        {
            var saved = await change.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
            saved.Fingerprint = new string('A', 64);
            Func<Task> tamper = () => change.SaveChangesAsync(testContext.CancellationToken);
            await tamper.Should().ThrowAsync<InvalidOperationException>();
        }
        await using (var delete = new CharactersContext(options))
        {
            var saved = await delete.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
            delete.Remove(saved);
            Func<Task> remove = () => delete.SaveChangesAsync(testContext.CancellationToken);
            await remove.Should().ThrowAsync<InvalidOperationException>();
        }
        await using (var processing = new CharactersContext(options))
        {
            var saved = await processing.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
            saved.Status = CharacterEditOperationStatuses.Ready;
            await processing.SaveChangesAsync(testContext.CancellationToken);
        }
        await using var verify = new CharactersContext(options);
        (await verify.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken)).Revision.Should().Be(1);
        var retained = await verify.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
        retained.RetainedAsEvidence.Should().BeTrue();
        retained.Fingerprint.Should().Be(operation.Fingerprint);
        retained.Status.Should().Be(CharacterEditOperationStatuses.Ready);

        var validator = new Mock<IOperationEvidenceCompositionValidator>();
        validator.Setup(value => value.RequiredOperationIds(It.IsAny<ICharacterComposition>()))
            .Returns(new[] { operation.OperationId });
        validator.Setup(value => value.ValidateOperationEvidence(It.IsAny<ICharacterComposition>(),
            It.IsAny<CharacterCompositionValidationContext>(), It.IsAny<CharacterOperationEvidenceSet>()))
            .Returns(new[] { new CharacterOperationFingerprintClaim(operation.OperationId,
                JsonSerializer.SerializeToElement(new { level = 2 })) });
        var validation = CharacterCompositionValidationContext.Persisted(character.Id.Value, owner, ruleset.Id,
            content, 1, new string('A', 64));
        (await CharacterOperationEvidenceValidation.ValidateAsync(verify, validator.Object, character.Build!.Composition,
            validation, CharacterOperationEvidencePhase.Persisted, null, null, testContext.CancellationToken))
            .Should().BeFalse();
        var foreign = CharacterCompositionValidationContext.Persisted(character.Id.Value, Guid.NewGuid(), ruleset.Id,
            content, 1, new string('A', 64));
        Func<Task> foreignEvidence = async () => await CharacterOperationEvidenceValidation.ValidateAsync(
            verify, validator.Object, character.Build.Composition, foreign,
            CharacterOperationEvidencePhase.Persisted, null, null, testContext.CancellationToken);
        await foreignEvidence.Should().ThrowAsync<InvalidCharacterStateException>();
        var noEvidenceBefore = new Mock<ICharacterComposition>().Object;
        validator.Setup(value => value.RequiredOperationIds(noEvidenceBefore)).Returns(Array.Empty<Guid>());
        var tentative = CharacterCompositionValidationContext.Tentative(character.Id.Value, owner, ruleset.Id,
            content, new string('A', 64), EditAcceptanceCandidate.Create(Guid.NewGuid(), 1), false);
        Func<Task> directIntroduction = async () => await CharacterOperationEvidenceValidation.ValidateAsync(
            verify, validator.Object, character.Build.Composition, tentative,
            CharacterOperationEvidencePhase.DirectCandidate, noEvidenceBefore, null, testContext.CancellationToken);
        await directIntroduction.Should().ThrowAsync<InvalidCharacterStateException>();
        await verify.Set<CharacterEditOperationRecord>().Where(item => item.OperationId == operation.OperationId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Fingerprint, new string('B', 64)),
                testContext.CancellationToken);
        Func<Task> corruptFingerprint = async () => await CharacterOperationEvidenceValidation.ValidateAsync(
            verify, validator.Object, character.Build.Composition, validation,
            CharacterOperationEvidencePhase.Persisted, null, null, testContext.CancellationToken);
        await corruptFingerprint.Should().ThrowAsync<InvalidCharacterStateException>();
    }

    private sealed class AmbiguousPreviewFactory(DbContextOptions<CharactersContext> options)
        : IDbContextFactory<CharactersContext>
    {
        private int _created;

        public CharactersContext CreateDbContext()
        {
            var call = Interlocked.Increment(ref _created);
            var builder = new DbContextOptionsBuilder<CharactersContext>(options);
            if (call == 2)
            {
                builder.AddInterceptors(new LostPreviewCommit());
            }
            if (call == 3)
            {
                builder.AddInterceptors(new FailedLookup());
            }
            return new CharactersContext(builder.Options);
        }
    }

    private sealed class LostPreviewCommit : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            throw new IOException("lost preview commit response");
        }
    }

    private sealed class FailedLookup : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            throw new IOException("receipt lookup unavailable");
        }
    }
}
