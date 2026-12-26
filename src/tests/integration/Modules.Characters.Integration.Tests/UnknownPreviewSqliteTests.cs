using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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

/// <summary>Verifies grandfathered origin handling against the SQLite model.</summary>
[TestClass]
public sealed class UnknownPreviewSqliteTests(TestContext testContext)
{
    [TestMethod]
    public async Task UnknownPreview_RetainsOriginAndCannotRegenerate()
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
        var character = Character.Create(owner, "SQLite unknown preview",
            new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        var factory = new PooledDbContextFactory<CharactersContext>(options);
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
        await new CharacterBuildStore(factory, registry, resolver, NullLogger<CharacterBuildStore>.Instance)
            .CreateAsync(character, testContext.CancellationToken);
        var store = new CharacterEditStore(factory, registry, resolver, NullLogger<CharacterEditStore>.Instance);
        const string kind = "dnd-advancement-level-edit";
        var operation = new CharacterEditOperationRequest(Guid.NewGuid(), kind, content, 0,
            CharacterOperationFingerprint.Create(character.Id.Value, kind, content, 0, new { level = 2 }));
        await store.PreparePreviewAsync(character.Id.Value, owner, operation,
            _ => Task.FromResult("{}"), testContext.CancellationToken);
        await using (var invalid = new CharactersContext(options))
        {
            var row = await invalid.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
            row.OperationOrigin = CharacterEditOperationOrigins.Direct;
            Func<Task> save = () => invalid.SaveChangesAsync(testContext.CancellationToken);
            await save.Should().ThrowAsync<DbUpdateException>();
        }
        await using (var context = new CharactersContext(options))
        {
            var row = await context.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
            row.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Preview);
            row.OperationOrigin = CharacterEditOperationOrigins.Unknown;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var generated = 0;
        Func<Task> retry = async () => await store.PreparePreviewAsync(character.Id.Value, owner, operation,
            _ => { generated++; return Task.FromResult("{}"); }, testContext.CancellationToken);
        await retry.Should().ThrowAsync<CharacterOperationConflictException>();
        generated.Should().Be(0);
        await store.FailInterruptedAsync(testContext.CancellationToken);
        var cancelled = await store.CancelPreviewAsync(character.Id.Value, owner, operation, testContext.CancellationToken);
        cancelled.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewCancelled);
        await using var verify = new CharactersContext(options);
        var saved = await verify.Set<CharacterEditOperationRecord>().SingleAsync(testContext.CancellationToken);
        saved.OperationOrigin.Should().Be(CharacterEditOperationOrigins.Unknown);
        saved.ValidateLifecycle();
    }

    [TestMethod]
    public void InsertValidation_RejectsUnknownAndWrongLifecycleOrigins()
    {
        var preview = new CharacterEditOperationRecord
        {
            FingerprintVersion = 2,
            OperationOrigin = CharacterEditOperationOrigins.Unknown,
            OperationKind = "dnd-advancement-level-edit",
            ExpectedRevision = 0,
            LifecycleState = CharacterEditOperationLifecycle.PreviewReady,
            Status = null,
            CapabilityPayload = "{}",
            CapabilityPayloadDigest = CharacterOperationPayload.Digest("{}")
        };
        preview.ValidateLifecycle();
        Action unknownInsert = () => preview.ValidateNewOrigin(CharacterEditOperationOrigins.Preview);
        unknownInsert.Should().Throw<InvalidCharacterStateException>();
        preview.OperationOrigin = CharacterEditOperationOrigins.Preview;
        preview.ValidateNewOrigin(CharacterEditOperationOrigins.Preview);
        Action wrongKind = () => preview.ValidateNewOrigin(CharacterEditOperationOrigins.Direct);
        wrongKind.Should().Throw<InvalidCharacterStateException>();

        var direct = new CharacterEditOperationRecord
        {
            FingerprintVersion = 2,
            OperationOrigin = CharacterEditOperationOrigins.Direct,
            OperationKind = "dnd-advancement-level-edit",
            ExpectedRevision = 0,
            Revision = 1,
            LifecycleState = CharacterEditOperationLifecycle.Accepted,
            Status = CharacterEditOperationStatuses.Pending
        };
        direct.ValidateNewOrigin(CharacterEditOperationOrigins.Direct);
        direct.OperationOrigin = CharacterEditOperationOrigins.Unknown;
        direct.ValidateLifecycle();
        Action unknownDirect = () => direct.ValidateNewOrigin(CharacterEditOperationOrigins.Direct);
        unknownDirect.Should().Throw<InvalidCharacterStateException>();
    }
}
