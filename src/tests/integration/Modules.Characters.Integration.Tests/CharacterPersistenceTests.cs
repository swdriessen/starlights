using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Application;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Modules.Characters.Integration.Tests.Fixtures;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Integration.Tests;

[TestClass]
public sealed class CharacterPersistenceTests(TestContext testContext)
{
    private string _directory = null!;
    private DbContextOptions<CharactersContext> _options = null!;
    private readonly FailingInsertInterceptor _failure = new();
    private ServiceProvider _capabilityServices = null!;
    private IPersistedCompositionContentValidatorResolver _productionResolver = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _directory = CharacterTestStorage.CreateDirectory("CharacterPersistence");
        _options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(_directory, "characters.db")};Pooling=False")
            .AddInterceptors(_failure).Options;
        await using var context = new CharactersContext(_options);
        await context.Database.EnsureCreatedAsync(testContext.CancellationToken);

        var capabilityServices = new ServiceCollection();
        capabilityServices.AddSingleton<ContentPackInterpreter>();
        capabilityServices.AddSingleton<IRulesetContentInterpreter<ContentPack>>(provider =>
            provider.GetRequiredService<ContentPackInterpreter>());
        capabilityServices.AddSingleton<IRulesetContentRegistration>(provider =>
            provider.GetRequiredService<ContentPackInterpreter>());
        capabilityServices.AddSingleton<ICharacterRuleset>(provider =>
            new Ruleset(provider.GetRequiredService<AuthoredCapabilityManifest>().Keys));
        capabilityServices.AddSingleton(DndMechanicRegistry.CreateDefault());
        capabilityServices.AddSingleton<CharacterContentRegistration,
            CharacterContentRegistration<ContentPack>>();
        capabilityServices.AddSingleton<RulesetContentRegistry>();
        capabilityServices.AddSingleton<ContentPackReader>();
        capabilityServices.AddSingleton<CharacterRulesets>();
        AuthoredCapabilityContent.AddTo(capabilityServices);
        capabilityServices.AddSingleton(Starlights.Application.Program.CreateCharacterContentCatalog);
        _capabilityServices = capabilityServices.BuildServiceProvider();
        _productionResolver = _capabilityServices
            .GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        _productionResolver.Should().BeSameAs(
            _capabilityServices.GetRequiredService<CharacterCapabilityRegistry>());
    }

    [TestCleanup]
    public void Cleanup()
    {
        _capabilityServices.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    [DataRow("DND5E5")]
    [DataRow("TEST")]
    [DataRow("both")]
    [DataRow("reversed")]
    public async Task FreshContexts_PreserveEachRulesetsAuthoritativeState(string configuration)
    {
        ICharacterRuleset[] modules = configuration switch
        {
            "DND5E5" => [new Ruleset()],
            "TEST" => [new TestRuleset()],
            "both" => [new Ruleset(), new TestRuleset()],
            _ => [new TestRuleset(), new Ruleset()]
        };
        var registry = new CharacterRulesets(modules);
        var store = Store(registry);
        var owner = Guid.NewGuid();
        foreach (var module in modules)
        {
            var content = new CharacterContentBinding("fixture", "1.2.3", "fixture:character");
            var created = Character.Create(owner, "Mira", new(module, content, module.Initialize(content)));
            await store.CreateAsync(created, CancellationToken.None);
            var loaded = await Store(registry).GetAsync(created.Id, owner, CancellationToken.None);
            loaded.Should().NotBeNull();
            loaded!.Id.Should().Be(created.Id);
            loaded.OwnerId.Should().Be(owner);
            loaded.Name.Should().Be("Mira");
            loaded.Build!.Content.Should().Be(content);
            loaded.Build.RulesetId.Should().Be(module.Id);
            if (module.Id == "TEST")
            {
                loaded.Build.Composition.Should().BeOfType<TestCharacterComposition>().Which.Marker.Should().Be("initialized-by-test");
            }
            else
            {
                loaded.Build.Composition.Should().BeOfType<CharacterComposition>().Which.Build.Stage.Should().Be("awaiting-choices");
            }

            (await store.GetAsync(created.Id, Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
        }
        (await store.ListAsync(Guid.NewGuid(), 0, CancellationToken.None)).Should().BeEmpty();
        (await store.ListAsync(owner, 0, CancellationToken.None)).Should().HaveCount(modules.Length);
    }

    [TestMethod]
    public async Task CharacterBuildStore_PreservesCurrentApplicationRollWriterShapeAndReconstitutesIt()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var initialized = (CharacterComposition)ruleset.Initialize(content);
        var rolls = new[]
        {
            new AbilityRoll([6, 5, 4, 3]),
            new AbilityRoll([4, 4, 3, 2]),
            new AbilityRoll([6, 6, 2, 1]),
            new AbilityRoll([5, 4, 4, 1]),
            new AbilityRoll([3, 3, 2, 1]),
            new AbilityRoll([6, 5, 5, 2])
        };
        var generation = new AbilityGeneration("application-rolls", rolls);
        var facts = new BuildFacts(initialized.Facts!.Choices, initialized.Facts.Inputs,
            initialized.Facts.Receipts, initialized.Facts.ArmorId, initialized.Facts.WeaponId,
            generation, initialized.Facts.OptionOverrides, initialized.Facts.SourceIds);
        var character = Character.Create(Guid.NewGuid(), "Application rolls",
            new(ruleset, content, new CharacterComposition(initialized.Build, facts)));

        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        string persistedComposition;
        await using (var context = new CharactersContext(_options))
        {
            persistedComposition = (await context.Set<CharacterBuildRecord>().SingleAsync(
                record => record.CharacterId == character.Id, testContext.CancellationToken)).Composition;
        }

        using (var json = JsonDocument.Parse(persistedComposition))
        {
            var root = json.RootElement;
            root.GetProperty("Build").GetProperty("Stage").GetString().Should().Be("awaiting-choices");
            root.TryGetProperty("build", out _).Should().BeFalse();
            var persistedGeneration = root.GetProperty("Facts").GetProperty("AbilityGeneration");
            persistedGeneration.GetProperty("Method").GetString().Should().Be("application-rolls");
            persistedGeneration.TryGetProperty("method", out _).Should().BeFalse();
            var persistedRolls = persistedGeneration.GetProperty("Rolls").EnumerateArray().ToArray();
            persistedRolls.Should().HaveCount(rolls.Length);
            for (var index = 0; index < rolls.Length; index++)
            {
                persistedRolls[index].GetProperty("Dice").EnumerateArray().Select(die => die.GetInt32())
                    .Should().Equal(rolls[index].Dice);
                persistedRolls[index].GetProperty("Total").GetInt32().Should().Be(rolls[index].Total);
            }
        }

        var loaded = await Store(registry).GetAsync(character.Id, character.OwnerId, testContext.CancellationToken);
        var restoredGeneration = ((CharacterComposition)loaded!.Build!.Composition).Facts!.AbilityGeneration;
        restoredGeneration.Method.Should().Be(generation.Method);
        restoredGeneration.Rolls.Should().HaveCount(rolls.Length);
        for (var index = 0; index < rolls.Length; index++)
        {
            restoredGeneration.Rolls[index].Dice.Should().Equal(rolls[index].Dice);
            restoredGeneration.Rolls[index].Total.Should().Be(rolls[index].Total);
        }

        await using var unchanged = new CharactersContext(_options);
        (await unchanged.Set<CharacterBuildRecord>().SingleAsync(
            record => record.CharacterId == character.Id, testContext.CancellationToken)).Composition
            .Should().Be(persistedComposition);
    }

    [TestMethod]
    public async Task FailureAfterRootInsert_RollsBackRootAndCompositionTogether()
    {
        var ruleset = new TestRuleset();
        var binding = new CharacterContentBinding("fixture", "1.0.0", "fixture:character");
        var character = Character.Create(Guid.NewGuid(), "Mira", new(ruleset, binding, ruleset.Initialize(binding)));
        _failure.FailNextInsert = true;
        var create = () => Store(new([ruleset])).CreateAsync(character, CancellationToken.None);
        await create.Should().ThrowAsync<DbUpdateException>();
        _failure.InsertsObserved.Should().BeGreaterThan(0);
        await using var context = new CharactersContext(_options);
        (await context.Set<Character>().CountAsync(testContext.CancellationToken)).Should().Be(0);
        (await context.Set<CharacterBuildRecord>().CountAsync(testContext.CancellationToken)).Should().Be(0);
    }

    [TestMethod]
    [DataRow("""{"Marker":"invalid"}""")]
    [DataRow("""{}""")]
    [DataRow("""{"Marker":"initialized-by-test","Marker":"initialized-by-test"}""")]
    [DataRow("""{"Marker":"initialized-by-test","Unexpected":true}""")]
    public async Task InvalidPersistedComposition_IsNotSilentlyReinitialized(string json)
    {
        var ruleset = new TestRuleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding("fixture", "1.0.0", "fixture:character");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Mira", new(ruleset, binding, ruleset.Initialize(binding)));
        await Store(registry).CreateAsync(character, CancellationToken.None);
        await using (var context = new CharactersContext(_options))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            record.Composition = json;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        var load = () => Store(registry).GetAsync(character.Id, owner, CancellationToken.None);
        await load.Should().ThrowAsync<Exception>();
        await using var unchanged = new CharactersContext(_options);
        (await unchanged.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken)).Composition.Should().Be(json);
    }

    private static CharacterEditOperationRequest CreateOperation(
        Guid characterId,
        CharacterContentBinding content,
        long expectedRevision,
        string operationKind,
        object intent,
        Guid? operationId = null)
    {
        var id = operationId ?? Guid.NewGuid();
        var fingerprint = CharacterOperationFingerprint.Create(
            characterId, operationKind, content, expectedRevision, intent);
        return new(id, operationKind, content, expectedRevision, fingerprint);
    }

    private CharacterBuildStore Store(
        CharacterRulesets registry,
        IPersistedCompositionContentValidatorResolver? contentValidatorResolver = null)
    {
        return new(new PooledDbContextFactory<CharactersContext>(_options), registry,
                contentValidatorResolver ?? _productionResolver, NullLogger<CharacterBuildStore>.Instance);
    }

    private CharacterEditStore EditStore(
        CharacterRulesets registry,
        IPersistedCompositionContentValidatorResolver? contentValidatorResolver = null)
    {
        return new(new PooledDbContextFactory<CharactersContext>(_options), registry,
                contentValidatorResolver ?? _productionResolver, NullLogger<CharacterEditStore>.Instance);
    }

    [TestMethod]
    public async Task AcceptAsync_RejectsMissingOrMismatchedPreparationWithoutWriting()
    {
        // arrange
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Before", new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var edits = EditStore(registry);
        var operation = CreateOperation(character.Id.Value, content, 0, "test-character-edit", new { name = "After" });

        // act
        var missing = () => edits.AcceptAsync(character, operation, testContext.CancellationToken);
        await missing.Should().ThrowAsync<InvalidOperationException>();
        character.Rename("After", EditAcceptanceCandidate.Create(Guid.NewGuid(), operation.ExpectedRevision));
        var mismatched = () => edits.AcceptAsync(character, operation, testContext.CancellationToken);

        // assert
        await mismatched.Should().ThrowAsync<InvalidOperationException>();
        var saved = await edits.ReadAsync(character.Id.Value, owner, testContext.CancellationToken);
        saved!.Character.Name.Should().Be("Before");
        saved.Revision.Should().Be(0);
        (await edits.FindOperationAsync(character.Id.Value, owner, operation.OperationId, testContext.CancellationToken))
            .Should().BeNull();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConfirmPreview_RejectsMissingOrMismatchedPreparationWithoutWriting(bool stampDifferentCandidate)
    {
        // arrange
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Before", new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var edits = EditStore(registry);
        var operation = CreateOperation(character.Id.Value, content, 0, "test-preview", new { value = 1 });
        await edits.PreparePreviewAsync(character.Id.Value, owner, operation,
            _ => Task.FromResult("{}"), testContext.CancellationToken);

        // act
        var confirm = () => edits.ConfirmPreviewAsync(character, owner, operation,
            (current, _, acceptance, _) =>
            {
                if (stampDifferentCandidate)
                {
                    current.Rename("After", EditAcceptanceCandidate.Create(Guid.NewGuid(), acceptance.ExpectedRevision));
                }

                return Task.FromResult(current);
            }, testContext.CancellationToken);

        // assert
        await confirm.Should().ThrowAsync<InvalidOperationException>();
        var saved = await edits.ReadAsync(character.Id.Value, owner, testContext.CancellationToken);
        saved!.Character.Name.Should().Be("Before");
        saved.Revision.Should().Be(0);
        (await edits.FindOperationAsync(character.Id.Value, owner, operation.OperationId, testContext.CancellationToken))
            .Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
    }

    [TestMethod]
    public async Task AcceptedFactsAndPendingReceipt_WhenPersistenceFails_RollBackTogether()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var root = Character.Create(owner, "Before", new(ruleset, content, ruleset.Initialize(content)));
        root.InitializeNavigation("concept");
        await Store(registry).CreateAsync(root, testContext.CancellationToken);
        var edits = EditStore(registry);
        _failure.FailNextInsert = true;
        var operation = new CharacterEditOperationRequest(
            Guid.NewGuid(), "test-character-edit", content, 0, new string('A', 64));
        root.Rename("Unsaved", EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision));
        var save = () => edits.AcceptAsync(root, operation, testContext.CancellationToken);
        await save.Should().ThrowAsync<DbUpdateException>();
        var saved = await edits.ReadAsync(root.Id, owner, testContext.CancellationToken);
        saved!.Character.Name.Should().Be("Before");
        saved.Revision.Should().Be(0);
        saved.Status.Should().Be("ready");
        await using var context = new CharactersContext(_options);
        (await context.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(0);
    }

    [TestMethod]
    public async Task PreparePreview_StoresOpaqueResultOnceAndReservesDirectWriteKey()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Preview", new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        var characterStore = Store(registry);
        await characterStore.CreateAsync(character, testContext.CancellationToken);
        var editStore = EditStore(registry);
        var request = CreateOperation(character.Id.Value, content, 0,
            "dnd-advancement-level-edit", new
            {
                level = 2,
                method = "application-roll"
            });
        var generated = 0;
        Task<string> Generate(CancellationToken _)
        {
            Interlocked.Increment(ref generated);
            return Task.FromResult("{\"opaque\":\"saved\"}");
        }

        var first = await editStore.PreparePreviewAsync(
            character.Id.Value, owner, request, Generate, testContext.CancellationToken);
        first.Should().BeOfType<CharacterPreviewOperation>();
        var preview = (CharacterPreviewOperation)first;
        preview.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        preview.ExpectedRevision.Should().Be(0);
        preview.CapabilityPayload.Should().Be("{\"opaque\":\"saved\"}");
        preview.CapabilityPayloadDigest.Should().Be(CharacterOperationPayload.Digest(preview.CapabilityPayload));

        var replay = await editStore.PreparePreviewAsync(
            character.Id.Value, owner, request, Generate, testContext.CancellationToken);
        replay.Should().BeEquivalentTo(first);
        generated.Should().Be(1);

        var directCharacter = (await editStore.ReadAsync(
            character.Id.Value, owner, testContext.CancellationToken))!.Character;
        var direct = CreateOperation(character.Id.Value, content, 0,
            "character-build-edit:NameCharacterRequest", new
            {
                name = "Must not accept"
            }, request.OperationId);
        directCharacter.Rename("Must not accept",
            EditAcceptanceCandidate.Create(direct.OperationId, direct.ExpectedRevision));
        (await editStore.AcceptAsync(directCharacter, direct, testContext.CancellationToken)).Should().BeFalse();

        var altered = CreateOperation(character.Id.Value, content, 0,
            request.OperationKind, new
            {
                level = 3,
                method = "application-roll"
            }, request.OperationId);
        Func<Task> reuse = () => editStore.PreparePreviewAsync(
            character.Id.Value, owner, altered, Generate, testContext.CancellationToken);
        await reuse.Should().ThrowAsync<CharacterOperationConflictException>();
        generated.Should().Be(1);

        await using var context = new CharactersContext(_options);
        var row = await context.Set<CharacterEditOperationRecord>().SingleAsync(
            item => item.CharacterId == character.Id && item.OperationId == request.OperationId,
            testContext.CancellationToken);
        row.ValidateLifecycle();
        row.FingerprintVersion.Should().Be(2);
        row.OperationKind.Should().Be(request.OperationKind);
        row.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        row.Revision.Should().BeNull();
        row.Status.Should().BeNull();
    }

    [TestMethod]
    public async Task PreviewTransitions_AcceptOnceCancelAndMarkStaleWithoutAcceptedRevision()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var acceptedCharacter = Character.Create(owner, "Confirm", new(ruleset, content, ruleset.Initialize(content)));
        acceptedCharacter.InitializeNavigation("concept");
        var characters = Store(registry);
        await characters.CreateAsync(acceptedCharacter, testContext.CancellationToken);
        var edits = EditStore(registry);

        var confirmRequest = CreateOperation(acceptedCharacter.Id.Value, content, 0,
            "dnd-advancement-level-edit", new
            {
                level = 2,
                method = "physical-roll",
                die = 7
            });
        await edits.PreparePreviewAsync(acceptedCharacter.Id.Value, owner, confirmRequest,
            _ => Task.FromResult("{\"accepted\":\"payload\"}"), testContext.CancellationToken);
        var edited = (await edits.ReadAsync(
            acceptedCharacter.Id.Value, owner, testContext.CancellationToken))!.Character;
        Task<Character> Apply(Character current, string payload, EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            payload.Should().Be("{\"accepted\":\"payload\"}");
            acceptance.OperationId.Should().Be(confirmRequest.OperationId);
            acceptance.ExpectedRevision.Should().Be(confirmRequest.ExpectedRevision);
            acceptance.AcceptedRevision.Should().Be(1);
            current.Rename("Confirmed", acceptance);
            return Task.FromResult(current);
        }

        var alteredConfirm = CreateOperation(acceptedCharacter.Id.Value, content, 0,
            "dnd-advancement-level-edit", new
            {
                level = 3,
                method = "physical-roll",
                die = 7
            },
            confirmRequest.OperationId);
        Func<Task> mismatch = () => edits.ConfirmPreviewAsync(
            edited, owner, alteredConfirm,
            (_, _, _, _) => throw new InvalidOperationException("Altered confirmation must not apply."),
            testContext.CancellationToken);
        await mismatch.Should().ThrowAsync<CharacterOperationConflictException>();
        var failedApply = () => edits.ConfirmPreviewAsync(
            edited, owner, confirmRequest,
            (_, _, _, _) => throw new InvalidOperationException("injected acceptance failure"),
            testContext.CancellationToken);
        await failedApply.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("injected acceptance failure");
        var stillPreview = await edits.FindOperationAsync(
            acceptedCharacter.Id.Value, owner, confirmRequest.OperationId, testContext.CancellationToken);
        stillPreview.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        (await edits.ReadAsync(acceptedCharacter.Id.Value, owner, testContext.CancellationToken))!
            .Revision.Should().Be(0);

        var accepted = await edits.ConfirmPreviewAsync(
            edited, owner, confirmRequest, Apply, testContext.CancellationToken);
        accepted.Should().BeOfType<CharacterAcceptedOperationReceipt>();
        var receipt = (CharacterAcceptedOperationReceipt)accepted;
        receipt.ExpectedRevision.Should().Be(0);
        receipt.AcceptedRevision.Should().Be(1);
        receipt.Status.Should().Be(CharacterEditOperationStatuses.Pending);
        receipt.CapabilityPayload.Should().Be("{\"accepted\":\"payload\"}");
        var replay = await edits.ConfirmPreviewAsync(
            edited, owner, confirmRequest,
            (_, _, _, _) => throw new InvalidOperationException("Accepted replay must not apply twice."),
            testContext.CancellationToken);
        replay.Should().BeEquivalentTo(accepted);
        (await edits.ReadAsync(acceptedCharacter.Id.Value, owner, testContext.CancellationToken))!
            .Revision.Should().Be(1);

        var cancelledCharacter = Character.Create(owner, "Cancel", new(ruleset, content, ruleset.Initialize(content)));
        cancelledCharacter.InitializeNavigation("concept");
        await characters.CreateAsync(cancelledCharacter, testContext.CancellationToken);
        var cancelRequest = CreateOperation(cancelledCharacter.Id.Value, content, 0,
            "dnd-advancement-level-edit", new
            {
                level = 2,
                method = "physical-roll",
                die = 4
            });
        await edits.PreparePreviewAsync(cancelledCharacter.Id.Value, owner, cancelRequest,
            _ => Task.FromResult("{\"cancel\":\"payload\"}"), testContext.CancellationToken);
        var alteredCancel = CreateOperation(cancelledCharacter.Id.Value, content, 0,
            cancelRequest.OperationKind, new
            {
                level = 3,
                method = "physical-roll",
                die = 4
            },
            cancelRequest.OperationId);
        Func<Task> cancelMismatch = () => edits.CancelPreviewAsync(
            cancelledCharacter.Id.Value, owner, alteredCancel, testContext.CancellationToken);
        await cancelMismatch.Should().ThrowAsync<CharacterOperationConflictException>();
        var cancelled = await edits.CancelPreviewAsync(
            cancelledCharacter.Id.Value, owner, cancelRequest, testContext.CancellationToken);
        cancelled.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewCancelled);
        (await edits.CancelPreviewAsync(
            cancelledCharacter.Id.Value, owner, cancelRequest, testContext.CancellationToken))
            .Should().BeEquivalentTo(cancelled);
        (await edits.ConfirmPreviewAsync(
            (await edits.ReadAsync(cancelledCharacter.Id.Value, owner, testContext.CancellationToken))!.Character,
            owner, cancelRequest,
            (_, _, _, _) => throw new InvalidOperationException("Cancelled preview must not be applied."),
            testContext.CancellationToken))
            .Should().BeEquivalentTo(cancelled);
        (await edits.ReadAsync(cancelledCharacter.Id.Value, owner, testContext.CancellationToken))!
            .Revision.Should().Be(0);

        var staleCharacter = Character.Create(owner, "Stale", new(ruleset, content, ruleset.Initialize(content)));
        staleCharacter.InitializeNavigation("concept");
        await characters.CreateAsync(staleCharacter, testContext.CancellationToken);
        var staleRequest = CreateOperation(staleCharacter.Id.Value, content, 0,
            "dnd-advancement-level-edit", new
            {
                level = 2,
                method = "application-roll"
            });
        await edits.PreparePreviewAsync(staleCharacter.Id.Value, owner, staleRequest,
            _ => Task.FromResult("{\"stale\":\"payload\"}"), testContext.CancellationToken);
        var unrelated = (await edits.ReadAsync(
            staleCharacter.Id.Value, owner, testContext.CancellationToken))!.Character;
        var direct = CreateOperation(staleCharacter.Id.Value, content, 0,
            "character-build-edit:NameCharacterRequest", new
            {
                name = "Unrelated accepted edit"
            });
        unrelated.Rename("Unrelated accepted edit",
            EditAcceptanceCandidate.Create(direct.OperationId, direct.ExpectedRevision));
        (await edits.AcceptAsync(unrelated, direct, testContext.CancellationToken)).Should().BeTrue();
        var collision = CreateOperation(staleCharacter.Id.Value, content, 0,
            "dnd-advancement-level-edit", new
            {
                level = 2,
                method = "application-roll"
            }, direct.OperationId);
        var generationAfterDirectWrite = 0;
        Func<Task> prepareCollision = async () => await edits.PreparePreviewAsync(
            staleCharacter.Id.Value, owner, collision, _ =>
            {
                Interlocked.Increment(ref generationAfterDirectWrite);
                return Task.FromResult("{\"must-not\":\"generate\"}");
            }, testContext.CancellationToken);
        await prepareCollision.Should().ThrowAsync<CharacterOperationConflictException>();
        generationAfterDirectWrite.Should().Be(0);

        var stale = await edits.ConfirmPreviewAsync(
            staleCharacter, owner, staleRequest,
            (_, _, _, _) => throw new InvalidOperationException("Stale preview must not be applied."),
            testContext.CancellationToken);
        stale.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        var unchangedAfterStale = await edits.ReadAsync(
            staleCharacter.Id.Value, owner, testContext.CancellationToken);
        unchangedAfterStale!.Revision.Should().Be(1);
        unchangedAfterStale.Character.Name.Should().Be("Unrelated accepted edit");
        await using var persisted = new CharactersContext(_options);
        var staleRow = await persisted.Set<CharacterEditOperationRecord>().SingleAsync(
            item => item.CharacterId == staleCharacter.Id && item.OperationId == staleRequest.OperationId,
            testContext.CancellationToken);
        staleRow.ValidateLifecycle();
        staleRow.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        staleRow.Revision.Should().BeNull();
        staleRow.Status.Should().BeNull();
    }

    [TestMethod]
    public async Task ConfirmPreview_WhenStoredContentPinChanges_MarksStaleWithoutChangingCharacter()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var expectedContent = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var currentContent = new CharacterContentBinding(
            expectedContent.PackId, "0.2.1", expectedContent.CharacterElementId);
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Pin changed", new(ruleset, expectedContent, ruleset.Initialize(expectedContent)));
        character.InitializeNavigation("concept");
        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        var edits = EditStore(registry);
        var operation = CreateOperation(character.Id.Value, expectedContent, 0,
            "dnd-advancement-level-edit", new
            {
                level = 2,
                method = "application-roll"
            });
        var generations = 0;
        var preview = await edits.PreparePreviewAsync(
            character.Id.Value, owner, operation,
            _ =>
            {
                generations++;
                return Task.FromResult("{\"opaque\":\"saved\"}");
            },
            testContext.CancellationToken);
        preview.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);

        await using (var context = new CharactersContext(_options))
        {
            var build = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            build.PackVersion = currentContent.PackVersion;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var current = await edits.ReadAsync(character.Id.Value, owner, testContext.CancellationToken);
        current.Should().NotBeNull();
        current!.Character.Build!.Content.Should().Be(currentContent);
        current.Revision.Should().Be(operation.ExpectedRevision);

        string compositionBefore;
        string? navigationBefore;
        long revisionBefore;
        string statusBefore;
        Guid? operationIdBefore;
        string? failureBefore;
        string? sheetBefore;
        long? sheetRevisionBefore;
        await using (var context = new CharactersContext(_options))
        {
            var build = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            compositionBefore = build.Composition;
            navigationBefore = build.NavigationJson;
            revisionBefore = build.Revision;
            statusBefore = build.Status;
            operationIdBefore = build.OperationId;
            failureBefore = build.Failure;
            sheetBefore = build.Sheet;
            sheetRevisionBefore = build.SheetRevision;
        }

        var applyCount = 0;
        var stale = await edits.ConfirmPreviewAsync(
            current.Character, owner, operation,
            (_, _, _, _) =>
            {
                applyCount++;
                throw new InvalidOperationException("A pin-stale preview must not be applied.");
            },
            testContext.CancellationToken);
        stale.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        applyCount.Should().Be(0);

        var after = await edits.ReadAsync(character.Id.Value, owner, testContext.CancellationToken);
        after.Should().NotBeNull();
        after!.Character.Name.Should().Be(current.Character.Name);
        after.Character.Build!.Content.Should().Be(currentContent);
        after.Revision.Should().Be(revisionBefore);
        after.Status.Should().Be(statusBefore);
        after.OperationId.Should().Be(operationIdBefore);
        after.Failure.Should().Be(failureBefore);
        after.Sheet.Should().Be(sheetBefore);
        after.SheetRevision.Should().Be(sheetRevisionBefore);
        generations.Should().Be(1);

        await using (var context = new CharactersContext(_options))
        {
            var build = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            build.Composition.Should().Be(compositionBefore);
            build.NavigationJson.Should().Be(navigationBefore);
            build.Revision.Should().Be(revisionBefore);
            build.Status.Should().Be(statusBefore);
            build.OperationId.Should().Be(operationIdBefore);
            build.Failure.Should().Be(failureBefore);
            build.Sheet.Should().Be(sheetBefore);
            build.SheetRevision.Should().Be(sheetRevisionBefore);

            var row = await context.Set<CharacterEditOperationRecord>().SingleAsync(
                item => item.CharacterId == character.Id && item.OperationId == operation.OperationId,
                testContext.CancellationToken);
            row.ValidateLifecycle();
            row.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewStale);
            row.Revision.Should().BeNull();
            row.Status.Should().BeNull();
        }

        var retry = await edits.ConfirmPreviewAsync(
            current.Character, owner, operation,
            (_, _, _, _) => throw new InvalidOperationException("A stale retry must not be applied."),
            testContext.CancellationToken);
        retry.Should().BeEquivalentTo(stale);
        var cancel = await edits.CancelPreviewAsync(
            character.Id.Value, owner, operation, testContext.CancellationToken);
        cancel.Should().BeEquivalentTo(stale);
        var prepareRetry = await edits.PreparePreviewAsync(
            character.Id.Value, owner, operation,
            _ =>
            {
                generations++;
                return Task.FromResult("{\"opaque\":\"must-not-reroll\"}");
            },
            testContext.CancellationToken);
        prepareRetry.Should().BeEquivalentTo(stale);
        generations.Should().Be(1);
    }

    [TestMethod]
    public async Task PreviewGenerationFailure_RollsBackTheUncommittedKeyAndPayload()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Rollback", new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var edits = EditStore(registry);
        var request = CreateOperation(character.Id.Value, content, 0,
            "dnd-advancement-level-edit", new
            {
                level = 2,
                method = "application-roll"
            });
        var fail = () => edits.PreparePreviewAsync(character.Id.Value, owner, request,
            _ => throw new InvalidOperationException("generation failed"), testContext.CancellationToken);
        await fail.Should().ThrowAsync<InvalidOperationException>().WithMessage("generation failed");
        (await edits.FindOperationAsync(
            character.Id.Value, owner, request.OperationId, testContext.CancellationToken)).Should().BeNull();

        var recovered = await edits.PreparePreviewAsync(character.Id.Value, owner, request,
            _ => Task.FromResult("{\"retry\":\"same-key\"}"), testContext.CancellationToken);
        recovered.Should().BeOfType<CharacterPreviewOperation>()
            .Which.CapabilityPayload.Should().Be("{\"retry\":\"same-key\"}");
    }

    [TestMethod]
    public async Task DirectAcceptedCorrection_CanRetainOpaqueCapabilityPayloadAndDigest()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Correction", new(ruleset, content, ruleset.Initialize(content)));
        character.InitializeNavigation("concept");
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var edits = EditStore(registry);
        var operation = CreateOperation(character.Id.Value, content, 0,
            "dnd-hp-gain-correction", new
            {
                gainId = Guid.NewGuid(),
                method = "physical-roll",
                die = 5
            });
        const string payload = "{\"target\":\"opaque\"}";

        character.EnsureNavigation("concept",
            EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision));
        (await edits.AcceptAsync(character, operation, testContext.CancellationToken, payload)).Should().BeTrue();
        var result = await edits.FindOperationAsync(
            character.Id.Value, owner, operation.OperationId, testContext.CancellationToken);
        result.Should().BeOfType<CharacterAcceptedOperationReceipt>();
        var receipt = (CharacterAcceptedOperationReceipt)result!;
        receipt.ExpectedRevision.Should().Be(0);
        receipt.AcceptedRevision.Should().Be(1);
        receipt.Status.Should().Be(CharacterEditOperationStatuses.Pending);
        receipt.CapabilityPayload.Should().Be(payload);
        receipt.CapabilityPayloadDigest.Should().Be(CharacterOperationPayload.Digest(payload));
    }

    [TestMethod]
    public void VersionTwoFingerprint_CanonicalizesObjectOrderAndBindsOperationContextAndOrderedIntent()
    {
        var characterId = Guid.NewGuid();
        var content = new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var first = CharacterOperationFingerprint.Create(
            characterId, "dnd-advancement-level-edit", content, 4, new
            {
                alpha = 1,
                beta = 2
            });
        var reordered = CharacterOperationFingerprint.Create(
            characterId, "dnd-advancement-level-edit", content, 4, new
            {
                beta = 2,
                alpha = 1
            });
        first.Should().Be(reordered);

        CharacterOperationFingerprint.Create(
            characterId, "dnd-hp-gain-correction", content, 4, new
            {
                alpha = 1,
                beta = 2
            })
            .Should().NotBe(first);
        CharacterOperationFingerprint.Create(
            characterId, "dnd-advancement-level-edit", content, 5, new
            {
                alpha = 1,
                beta = 2
            })
            .Should().NotBe(first);
        CharacterOperationFingerprint.Create(
            characterId, "dnd-advancement-level-edit",
            new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default"),
            4, new
            {
                alpha = 1,
                beta = 2
            }).Should().NotBe(first);
        CharacterOperationFingerprint.Create(
            Guid.NewGuid(), "dnd-advancement-level-edit", content, 4, new
            {
                alpha = 1,
                beta = 2
            })
            .Should().NotBe(first);
        CharacterOperationFingerprint.Create(
            characterId, "dnd-advancement-level-edit", content, 4, new
            {
                values = new[] { 1, 2 }
            })
            .Should().NotBe(CharacterOperationFingerprint.Create(
                characterId, "dnd-advancement-level-edit", content, 4, new
                {
                    values = new[] { 2, 1 }
                }));
    }

    [TestMethod]
    public async Task RestartRecovery_FailsOnlyAcceptedPendingOperationsAndKeepsBuildRecoverySeparate()
    {
        static CharacterEditOperationRecord Preview(
            CharacterId characterId,
            Guid operationId,
            string lifecycleState)
            => new()
            {
                CharacterId = characterId,
                OperationId = operationId,
                Fingerprint = new string('F', 64),
                FingerprintVersion = 2,
                OperationOrigin = CharacterEditOperationOrigins.Preview,
                OperationKind = "dnd-advancement-level-edit",
                ExpectedRevision = 2,
                LifecycleState = lifecycleState,
                Status = null,
                CapabilityPayload = "{}",
                CapabilityPayloadDigest = CharacterOperationPayload.Digest("{}")
            };

        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var character = Character.Create(Guid.NewGuid(), "Recovery", new(ruleset, content, ruleset.Initialize(content)));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        var acceptedLegacyId = Guid.NewGuid();
        var acceptedV2Id = Guid.NewGuid();
        var previewReadyId = Guid.NewGuid();
        var previewStaleId = Guid.NewGuid();
        var previewCancelledId = Guid.NewGuid();
        await using (var context = new CharactersContext(_options))
        {
            var build = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            build.Revision = 2;
            build.Status = CharacterEditOperationStatuses.Pending;
            build.OperationId = acceptedV2Id;

            context.AddRange(
                new CharacterEditOperationRecord
                {
                    CharacterId = character.Id,
                    OperationId = acceptedLegacyId,
                    Revision = 1,
                    Fingerprint = new string('A', 64),
                    FingerprintVersion = 1,
                    LifecycleState = CharacterEditOperationLifecycle.Accepted,
                    Status = CharacterEditOperationStatuses.Pending
                },
                new CharacterEditOperationRecord
                {
                    CharacterId = character.Id,
                    OperationId = acceptedV2Id,
                    Revision = 2,
                    Fingerprint = new string('B', 64),
                    FingerprintVersion = 2,
                    OperationOrigin = CharacterEditOperationOrigins.Direct,
                    OperationKind = "dnd-advancement-level-edit",
                    ExpectedRevision = 1,
                    LifecycleState = CharacterEditOperationLifecycle.Accepted,
                    Status = CharacterEditOperationStatuses.Pending
                },
                Preview(character.Id, previewReadyId, CharacterEditOperationLifecycle.PreviewReady),
                Preview(character.Id, previewStaleId, CharacterEditOperationLifecycle.PreviewStale),
                Preview(character.Id, previewCancelledId, CharacterEditOperationLifecycle.PreviewCancelled));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        await EditStore(registry).FailInterruptedAsync(testContext.CancellationToken);

        await using var recovered = new CharactersContext(_options);
        var operationRows = await recovered.Set<CharacterEditOperationRecord>()
            .OrderBy(record => record.OperationId)
            .ToArrayAsync(testContext.CancellationToken);
        operationRows.Where(record => record.LifecycleState == CharacterEditOperationLifecycle.Accepted)
            .Should().OnlyContain(record =>
                record.Status == CharacterEditOperationStatuses.Failed
                && record.Failure == "Calculation was interrupted by an application restart. Submit an edit to recalculate.");
        operationRows.Where(record => record.LifecycleState != CharacterEditOperationLifecycle.Accepted)
            .Should().OnlyContain(record => record.Status == null && record.Revision == null);
        operationRows.Should().HaveCount(5);

        var recoveredBuild = await recovered.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
        recoveredBuild.Status.Should().Be(CharacterEditOperationStatuses.Failed);
        recoveredBuild.Sheet.Should().BeNull();
        recoveredBuild.SheetRevision.Should().BeNull();
    }

    [TestMethod]
    public async Task RestartRecovery_CorruptReceiptFailsVisiblyWithoutRepairingAnyPendingState()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var character = Character.Create(Guid.NewGuid(), "Corrupt recovery", new(ruleset, content, ruleset.Initialize(content)));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var acceptedOperationId = Guid.NewGuid();
        var corruptOperationId = Guid.NewGuid();

        await using (var context = new CharactersContext(_options))
        {
            var build = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            build.Revision = 1;
            build.Status = CharacterEditOperationStatuses.Pending;
            build.OperationId = acceptedOperationId;
            context.Add(new CharacterEditOperationRecord
            {
                CharacterId = character.Id,
                OperationId = acceptedOperationId,
                Revision = 1,
                Fingerprint = new string('A', 64),
                FingerprintVersion = 1,
                LifecycleState = CharacterEditOperationLifecycle.Accepted,
                Status = CharacterEditOperationStatuses.Pending
            });
            await context.SaveChangesAsync(testContext.CancellationToken);

            await context.Database.OpenConnectionAsync(testContext.CancellationToken);
            try
            {
                await context.Database.ExecuteSqlRawAsync(
                    "PRAGMA ignore_check_constraints = ON",
                    testContext.CancellationToken);
                context.Add(new CharacterEditOperationRecord
                {
                    CharacterId = character.Id,
                    OperationId = corruptOperationId,
                    Revision = null,
                    Fingerprint = new string('B', 64),
                    FingerprintVersion = 1,
                    LifecycleState = CharacterEditOperationLifecycle.Accepted,
                    Status = CharacterEditOperationStatuses.Pending
                });
                await context.SaveChangesAsync(testContext.CancellationToken);
            }
            finally
            {
                await context.Database.CloseConnectionAsync();
            }
        }

        Func<Task> recover = () => EditStore(registry).FailInterruptedAsync(testContext.CancellationToken);
        await recover.Should().ThrowAsync<InvalidCharacterStateException>()
            .WithMessage("Saved Character operation lifecycle metadata is invalid.");

        await using var unchanged = new CharactersContext(_options);
        var operationRows = await unchanged.Set<CharacterEditOperationRecord>()
            .OrderBy(record => record.OperationId)
            .ToArrayAsync(testContext.CancellationToken);
        operationRows.Should().OnlyContain(record => record.Status == CharacterEditOperationStatuses.Pending);
        operationRows.Should().ContainSingle(record => record.OperationId == corruptOperationId
            && record.LifecycleState == CharacterEditOperationLifecycle.Accepted
            && record.Revision == null);
        (await unchanged.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken))
            .Status.Should().Be(CharacterEditOperationStatuses.Pending);
    }

    [TestMethod]
    public void CorruptOperationLifecycleStatusOrRevision_IsRejectedWithoutRepair()
    {
        CharacterEditOperationRecord[] corruptRecords =
        [
            new()
            {
                FingerprintVersion = 1,
                LifecycleState = CharacterEditOperationLifecycle.Accepted,
                Revision = null,
                Status = CharacterEditOperationStatuses.Pending
            },
            new()
            {
                FingerprintVersion = 1,
                LifecycleState = CharacterEditOperationLifecycle.Accepted,
                Revision = 1,
                Status = null
            },
            new()
            {
                FingerprintVersion = 1,
                LifecycleState = CharacterEditOperationLifecycle.PreviewReady,
                Revision = null,
                Status = null
            },
            new()
            {
                FingerprintVersion = 2,
                OperationKind = "dnd-advancement-level-edit",
                ExpectedRevision = 0,
                LifecycleState = CharacterEditOperationLifecycle.Accepted,
                Revision = 2,
                Status = CharacterEditOperationStatuses.Pending
            },
            new()
            {
                FingerprintVersion = 2,
                OperationKind = "dnd-advancement-level-edit",
                ExpectedRevision = 0,
                LifecycleState = CharacterEditOperationLifecycle.PreviewReady,
                Revision = 1,
                Status = null,
                CapabilityPayload = "{}",
                CapabilityPayloadDigest = new string('C', 64)
            },
            new()
            {
                FingerprintVersion = 2,
                OperationKind = "dnd-advancement-level-edit",
                ExpectedRevision = 0,
                LifecycleState = CharacterEditOperationLifecycle.PreviewReady,
                Revision = null,
                Status = CharacterEditOperationStatuses.Pending,
                CapabilityPayload = "{}",
                CapabilityPayloadDigest = new string('D', 64)
            },
            new()
            {
                FingerprintVersion = 1,
                LifecycleState = CharacterEditOperationLifecycle.Accepted,
                Revision = 1,
                Status = "completed"
            },
            new()
            {
                FingerprintVersion = 2,
                OperationKind = "dnd-advancement-level-edit",
                ExpectedRevision = 0,
                LifecycleState = "Preparing",
                Revision = null,
                Status = null,
                CapabilityPayload = "{}",
                CapabilityPayloadDigest = new string('E', 64)
            }
        ];

        foreach (var record in corruptRecords)
        {
            var lifecycleState = record.LifecycleState;
            var revision = record.Revision;
            var status = record.Status;
            Action validate = record.ValidateLifecycle;
            validate.Should().Throw<InvalidCharacterStateException>();
            record.LifecycleState.Should().Be(lifecycleState);
            record.Revision.Should().Be(revision);
            record.Status.Should().Be(status);
        }
    }

    [TestMethod]
    public async Task OriginalPinnedComposition_ReopensWithoutAddingMechanicsOrRebinding()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var root = Character.Create(owner, "Existing", new(ruleset, content, ruleset.Initialize(content)));
        await Store(registry).CreateAsync(root, testContext.CancellationToken);
        const string original = """{"Build":{"Stage":"awaiting-choices"}}""";
        await using (var context = new CharactersContext(_options))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            record.Composition = original;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        var restored = await Store(registry).GetAsync(root.Id, owner, testContext.CancellationToken);
        restored!.Build!.Content.Should().Be(content);
        restored.Build.Composition.Should().BeOfType<CharacterComposition>().Which.Facts.Should().BeNull();
        await using var unchanged = new CharactersContext(_options);
        (await unchanged.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken)).Composition.Should().Be(original);
    }

    [TestMethod]
    public async Task UnrecognizedBindings_KeepStructuralValidationAndDoNotImplyPinSupport()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var composition = ruleset.Initialize(new(
            "srd-5.2.1", "0.1.0", "srd521:character:default"));
        var unrecognizedBindings = new[]
        {
            new CharacterContentBinding("srd-5.2.1", "1.0.0", "srd521:character:default"),
            new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:other")
        };

        foreach (var binding in unrecognizedBindings)
        {
            var character = Character.Create(
                Guid.NewGuid(), "Unrecognized binding", new(ruleset, binding, composition));
            await Store(registry).CreateAsync(character, testContext.CancellationToken);

            string originalJson;
            await using (var beforeRead = new CharactersContext(_options))
            {
                var originalRecord = await beforeRead.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == character.Id, testContext.CancellationToken);
                originalJson = originalRecord.Composition;
            }

            var reopened = await Store(registry).GetAsync(
                character.Id, character.OwnerId, testContext.CancellationToken);
            reopened!.Build!.Content.Should().Be(binding);
            var reopenedComposition = reopened.Build.Composition.Should()
                .BeOfType<CharacterComposition>().Subject;
            reopenedComposition.Facts.Should().BeNull();
            var readFacts = () => BuildRules.Facts(reopenedComposition);
            readFacts.Should().Throw<InvalidOperationException>()
                .WithMessage("*does not support reference mechanics*");

            await using var unchanged = new CharactersContext(_options);
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(originalJson);
            record.Revision.Should().Be(0);
        }
    }

    [TestMethod]
    public async Task LegacyPins_BothStoresPreserveAbsentFactsAndRejectUnsupportedExtensionWithoutF05Resolution()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var legacyBindings = new[]
        {
            new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:default"),
            new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default")
        };
        foreach (var binding in legacyBindings)
        {
            var initialized = (CharacterComposition)ruleset.Initialize(binding);
            var objectFactsComposition = new CharacterComposition(initialized.Build, BuildFacts.Empty);
            var absentObjectJson = JsonSerializer.Serialize(objectFactsComposition);
            var unsupportedObject = JsonNode.Parse(absentObjectJson)!.AsObject();
            unsupportedObject["Facts"]!["Advancement"] = new JsonObject();
            var unsupportedExtensionJson = unsupportedObject.ToJsonString();
            var explicitNullObject = JsonNode.Parse(absentObjectJson)!.AsObject();
            explicitNullObject["Facts"]!["Advancement"] = null;
            var explicitNullJson = explicitNullObject.ToJsonString();
            var wieldObject = JsonNode.Parse(absentObjectJson)!.AsObject();
            wieldObject["Facts"]!["WieldIntents"] = null;
            var wieldJson = wieldObject.ToJsonString();
            var duplicateJson = unsupportedExtensionJson.Replace(
                "\"Advancement\":{}", "\"Advancement\":{},\"Advancement\":null", StringComparison.Ordinal);
            var cases = new (string Name, string Json, Type? Failure)[]
            {
                ("omitted Facts", """{"Build":{"Stage":"awaiting-choices"}}""", null),
                ("outer Facts null", """{"Build":{"Stage":"awaiting-choices"},"Facts":null}""", null),
                ("Facts object without retired fields", absentObjectJson, null),
                ("unsupported Advancement object", unsupportedExtensionJson, typeof(InvalidCharacterStateException)),
                ("unsupported null Advancement", explicitNullJson, typeof(InvalidCharacterStateException)),
                ("unsupported null WieldIntents", wieldJson, typeof(InvalidCharacterStateException)),
                ("duplicate unsupported Advancement", duplicateJson, typeof(InvalidCharacterStateException))
            };

            var character = Character.Create(
                Guid.NewGuid(), "Legacy extension probe", new(ruleset, binding, objectFactsComposition));
            await Store(registry).CreateAsync(character, testContext.CancellationToken);
            foreach (var (name, json, expectedFailure) in cases)
            {
                foreach (var useEditStore in new[] { false, true })
                {
                    await SetPersistedComposition(character.Id, json);
                    var resolver = CreateF05Resolver();
                    if (useEditStore)
                    {
                        var read = () => EditStore(registry, resolver).ReadAsync(
                            character.Id, character.OwnerId, testContext.CancellationToken);
                        if (expectedFailure is null)
                        {
                            (await read()).Should().NotBeNull(name);
                        }
                        else
                        {
                            await read.Should().ThrowAsync<InvalidCharacterStateException>(name);
                        }
                    }
                    else
                    {
                        var read = () => Store(registry, resolver).GetAsync(
                            character.Id, character.OwnerId, testContext.CancellationToken);
                        if (expectedFailure is null)
                        {
                            (await read()).Should().NotBeNull(name);
                        }
                        else
                        {
                            await read.Should().ThrowAsync<InvalidCharacterStateException>(name);
                        }
                    }

                    resolver.ResolutionCount.Should().Be(0, $"{binding.PackVersion}: {name}");
                    await using var unchanged = new CharactersContext(_options);
                    var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                        row => row.CharacterId == character.Id, testContext.CancellationToken);
                    record.Composition.Should().Be(json, $"{binding.PackVersion}: {name}");
                    record.Revision.Should().Be(0, $"{binding.PackVersion}: {name}");
                }
            }
        }
    }

    [TestMethod]
    public async Task TestRulesetReconstitution_DoesNotInvokeRejectingPersistedContentResolver()
    {
        var ruleset = new TestRuleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding("fixture", "1.0.0", "fixture:character");
        var character = Character.Create(
            Guid.NewGuid(), "Policy-free TEST", new(ruleset, binding, ruleset.Initialize(binding)));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var resolver = new FailingPersistedCompositionContentValidatorResolver(
            new CompositionContentValidatorConfigurationException(
                "The policy-free TEST host must not resolve F05 content."));

        var reopened = await Store(registry, resolver).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);

        reopened.Should().NotBeNull();
        reopened!.Build!.Composition.Should().BeOfType<TestCharacterComposition>();
        resolver.ResolutionCount.Should().Be(0);
    }

    [TestMethod]
    public void FailureInjectingRuleset_ForwardsContentBoundValidation()
    {
        var wrapper = new FailureInjectingCharacterRuleset();
        var inner = new Ruleset();
        var binding = new CharacterContentBinding(
            "srd-5.2.1", "0.2.0", "srd521:character:default");
        var valid = (CharacterComposition)inner.Initialize(binding);

        wrapper.ThrowArgumentException();
        var injected = () => new CharacterBuild(wrapper, binding, valid);
        injected.Should().Throw<ArgumentException>()
            .WithMessage("Injected test Ruleset argument failure.");
        wrapper.RequiredValidatorKeys.Should().Equal(inner.RequiredValidatorKeys);
        wrapper.RequiredValidatorFor(binding).Should().Be(inner.RequiredValidatorFor(binding));
        wrapper.RequiredValidatorFor(new("srd-5.2.1", "0.2.0", "srd521:character:default"))
            .Should().BeNull();
    }

    private async Task SetPersistedComposition(Guid characterId, string json)
    {
        await using var context = new CharactersContext(_options);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == characterId, testContext.CancellationToken);
        record.Composition = json;
        await context.SaveChangesAsync(testContext.CancellationToken);
    }

    private CountingPersistedCompositionContentValidatorResolver CreateF05Resolver()
    {
        return new(_productionResolver);
    }

    private sealed class CountingPersistedCompositionContentValidatorResolver(
        IPersistedCompositionContentValidatorResolver inner) : IPersistedCompositionContentValidatorResolver
    {
        public int ResolutionCount
        {
            get; private set;
        }

        public IPersistedCompositionContentValidator ResolveRequired(
            CharacterCapabilityKey key,
            Type expectedCompositionType)
        {
            ResolutionCount++;
            return inner.ResolveRequired(key, expectedCompositionType);
        }
    }

    private sealed class FailingPersistedCompositionContentValidatorResolver(Exception failure)
        : IPersistedCompositionContentValidatorResolver
    {
        public int ResolutionCount
        {
            get; private set;
        }

        public IPersistedCompositionContentValidator ResolveRequired(
            CharacterCapabilityKey key,
            Type expectedCompositionType)
        {
            ResolutionCount++;
            throw failure;
        }
    }

    internal sealed class FailingInsertInterceptor : DbCommandInterceptor
    {
        public bool FailNextInsert
        {
            get; set;
        }
        public int InsertsObserved
        {
            get; private set;
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("INSERT", StringComparison.Ordinal))
            {
                InsertsObserved++;
                if (FailNextInsert)
                {
                    FailNextInsert = false;
                    result.Dispose();
                    throw new InvalidOperationException("Injected failure after an insert.");
                }
            }
            return ValueTask.FromResult(result);
        }
    }
}
