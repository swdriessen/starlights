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
using Starlights.Application.Content;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Integration.Tests.Fixtures;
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
        capabilityServices.AddSingleton<RulesetContentRegistry>();
        capabilityServices.AddSingleton<ContentPackReader>();
        F05CharacterAdvancementContent.AddTo(capabilityServices);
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

    private static (
        Character Character,
        CharacterRulesets Registry,
        CharacterContentBinding Binding,
        BuildRules Rules,
        CharacterAdvancementCapabilityProvider Provider)
        CreateF05CorrectionCharacter(Guid ownerId)
    {
        const string characterElementId = "srd521:character:default";
        const string fighterElementId = "srd521:class:fighter";
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", characterElementId);
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(
            new RulesetContentRegistry([interpreter])).Read(stream));
        var provider = new CharacterAdvancementCapabilityProvider(
            new("DND5E5", binding.PackId, binding.PackVersion, binding.CharacterElementId,
                "character-advancement", 1),
            pack.RawPackSha256,
            pack.Elements[fighterElementId].Property<FighterAdvancementProperty>()!,
            pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(
            ownerId, "Fighter correction", new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.InitializeNavigation("concept");
        var fixtureEdit = EditAcceptanceCandidate.Create(Guid.NewGuid(), 0);
        character.ChangeAbilityGeneration(rules, "physical-dice", false, fixtureEdit, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 14 }, fixtureEdit, provider);
        character.RecordChoice(
            rules, $"{characterElementId}/class", [fighterElementId], fixtureEdit, provider);
        var entryId = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!
            .Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entryId, 3,
            [
                new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)
            ]), fixtureEdit, provider);
        return (character, new CharacterRulesets([new Ruleset()]), binding, rules, provider);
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
    public async Task ApplicationGainCorrectionPreview_ConfirmsOnceAndReplaysWithoutRerolling()
    {
        var owner = Guid.NewGuid();
        var fixture = CreateF05CorrectionCharacter(owner);
        var characters = Store(fixture.Registry);
        await characters.CreateAsync(fixture.Character, testContext.CancellationToken);
        var edits = EditStore(fixture.Registry);
        var initialGain = BuildRules.Facts(fixture.Character.Build!.Composition).Advancement!
            .HitPointGains.Single(gain => gain.ClassLevel == 2);
        var operationId = Guid.NewGuid();
        var request = CreateOperation(
            fixture.Character.Id.Value,
            fixture.Binding,
            expectedRevision: 0,
            "dnd-hp-gain-correction",
            new
            {
                gainId = initialGain.GainId,
                method = "application-roll"
            },
            operationId);
        var generated = 0;
        var prepared = await edits.PreparePreviewAsync(
            fixture.Character.Id.Value,
            owner,
            request,
            _ =>
            {
                generated++;
                return Task.FromResult(JsonSerializer.Serialize(
                    fixture.Provider.GenerateApplicationGainCorrectionPreview(
                        fixture.Character.Build!.Composition,
                        operationId,
                        Guid.Parse(initialGain.GainId))));
            },
            testContext.CancellationToken);
        prepared.Should().BeOfType<CharacterPreviewOperation>()
            .Which.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        var savedPreview = JsonSerializer.Deserialize<FighterApplicationGainCorrectionPreview>(
            ((CharacterPreviewOperation)prepared).CapabilityPayload)!;
        savedPreview.OperationId.Should().Be(operationId);
        savedPreview.GainId.Should().Be(Guid.Parse(initialGain.GainId));
        savedPreview.Method.Should().Be(FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll);
        savedPreview.RawInput.Should().BeInRange(1, fixture.Provider.Advancement.HitPointDie);

        var repeatedPrepare = await edits.PreparePreviewAsync(
            fixture.Character.Id.Value,
            owner,
            request,
            _ => throw new InvalidOperationException("A matching correction preview must not reroll."),
            testContext.CancellationToken);
        repeatedPrepare.Should().BeEquivalentTo(prepared);
        generated.Should().Be(1);
        var unchanged = await edits.ReadAsync(
            fixture.Character.Id.Value, owner, testContext.CancellationToken);
        unchanged!.Revision.Should().Be(0);
        BuildRules.Facts(unchanged.Character.Build!.Composition).Advancement!
            .HitPointGains.Single(gain => gain.GainId == initialGain.GainId)
            .Should().BeEquivalentTo(initialGain);
        Func<Task> unauthorizedConfirm = async () =>
        {
            await edits.ConfirmPreviewAsync(
                unchanged.Character,
                Guid.NewGuid(),
                request,
                (_, _, _, _) => throw new InvalidOperationException("An unauthorized correction must not be applied."),
                testContext.CancellationToken);
        };
        await unauthorizedConfirm.Should().ThrowAsync<CharacterOperationConflictException>();
        var afterUnauthorized = await edits.ReadAsync(
            fixture.Character.Id.Value, owner, testContext.CancellationToken);
        afterUnauthorized!.Revision.Should().Be(0);
        BuildRules.Facts(afterUnauthorized.Character.Build!.Composition).Advancement!
            .HitPointGains.Single(gain => gain.GainId == initialGain.GainId)
            .Should().BeEquivalentTo(initialGain);

        var applyCount = 0;
        async Task<Character> Confirm(Character current, string payload, EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            acceptance.OperationId.Should().Be(request.OperationId);
            acceptance.ExpectedRevision.Should().Be(request.ExpectedRevision);
            applyCount++;
            var preview = JsonSerializer.Deserialize<FighterApplicationGainCorrectionPreview>(payload)!;
            current.ApplyCompositionEdit(
                fixture.Rules, fixture.Provider, preview.ToConfirmedCommand(), acceptance, fixture.Provider);
            await Task.Yield();
            return current;
        }

        var accepted = await edits.ConfirmPreviewAsync(
            unchanged.Character, owner, request, Confirm, testContext.CancellationToken);
        accepted.Should().BeOfType<CharacterAcceptedOperationReceipt>();
        var receipt = (CharacterAcceptedOperationReceipt)accepted;
        receipt.AcceptedRevision.Should().Be(1);
        receipt.CapabilityPayload.Should().Be(((CharacterPreviewOperation)prepared).CapabilityPayload);
        applyCount.Should().Be(1);
        generated.Should().Be(1);

        var acceptedState = await edits.ReadAsync(
            fixture.Character.Id.Value, owner, testContext.CancellationToken);
        acceptedState!.Revision.Should().Be(1);
        var corrected = BuildRules.Facts(acceptedState.Character.Build!.Composition).Advancement!
            .HitPointGains.Single(gain => gain.GainId == initialGain.GainId);
        corrected.Method.Should().Be(FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll);
        corrected.RawInput.Should().Be(savedPreview.RawInput);
        corrected.ConstitutionModifierAtGain.Should().Be(2);
        corrected.AcceptedBase.Should().Be(Math.Max(1, savedPreview.RawInput + 2));
        corrected.LastCorrectionOperationId.Should().Be(operationId);

        var replay = await edits.ConfirmPreviewAsync(
            acceptedState.Character,
            owner,
            request,
            (_, _, _, _) => throw new InvalidOperationException("An accepted correction must not apply twice."),
            testContext.CancellationToken);
        replay.Should().BeEquivalentTo(accepted);
        applyCount.Should().Be(1);
        generated.Should().Be(1);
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
    public async Task F05AdvancementFacts_PersistReopenWithoutReadWritesAndOldPinsOmitTheExtension()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var pack = ReadF05Pack();
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var buildRules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)buildRules.Initialize(binding);
        var facts = BuildRules.Facts(initialized);
        var emptyCharacter = Character.Create(
            Guid.NewGuid(), "Empty F05", new(ruleset, binding, initialized));
        await Store(registry).CreateAsync(emptyCharacter, testContext.CancellationToken);
        string emptyJson;
        await using (var beforeEmptyRead = new CharactersContext(_options))
        {
            var record = await beforeEmptyRead.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == emptyCharacter.Id, testContext.CancellationToken);
            emptyJson = record.Composition;
            record.Revision.Should().Be(0);
        }

        var reopenedEmpty = await Store(registry).GetAsync(
            emptyCharacter.Id, emptyCharacter.OwnerId, testContext.CancellationToken);
        reopenedEmpty!.Build!.Content.Should().Be(binding);
        BuildRules.Facts(reopenedEmpty.Build.Composition).Advancement.Should()
            .BeEquivalentTo(CurrentVersion(FighterAdvancementFacts.Empty));
        await using (var unchangedEmpty = new CharactersContext(_options))
        {
            var record = await unchangedEmpty.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == emptyCharacter.Id, testContext.CancellationToken);
            record.Composition.Should().Be(emptyJson);
            record.Composition.Should().Contain("\"Advancement\"");
            record.Revision.Should().Be(0);
        }

        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var initializedChoices = (CharacterComposition)buildRules.RecordChoice(
            initialized, "srd521:character:default/class", ["srd521:class:fighter"]);
        var fightingStyleSelection = buildRules.View(initializedChoices).Selections.Single(selection =>
            selection.CandidateResults.Any(candidate => candidate.Element.Id == "srd521:fighting-style:defense"));
        var withPriorDefense = (CharacterComposition)buildRules.RecordChoice(
            initializedChoices, fightingStyleSelection.Id, ["srd521:fighting-style:defense"]);
        facts = BuildRules.Facts(withPriorDefense);

        var advancement = lifecycle.StartFighter(BuildRules.Facts(initialized).Advancement!,
            Guid.Parse("55555555-5555-4555-8555-555555555555"), "srd521:character:default/class", null);
        advancement = lifecycle.SetFighterLevel(advancement, advancement.Entries[0].EntryId, 7,
            Enumerable.Range(2, 6)
                .Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                    level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray(), null);
        var classChoices = new[]
        {
            new FighterAdvancementFacts.ClassChoice(
                advancement.Entries[0].EntryId,
                ["srd521:class:fighter", "class-level:3"],
                "subclass",
                ["srd521:subclass:champion"]),
            new FighterAdvancementFacts.ClassChoice(
                advancement.Entries[0].EntryId,
                ["srd521:class:fighter", "class-level:4"],
                "advancement",
                ["srd521:origin-feat:alert", "srd521:origin-feat:savage-attacker"]),
            new FighterAdvancementFacts.ClassChoice(
                advancement.Entries[0].EntryId,
                ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"],
                "fighting-style",
                ["srd521:fighting-style:defense"])
        };
        facts.Choices[fightingStyleSelection.Id].Should().Equal("srd521:fighting-style:defense");
        classChoices.Single(choice => choice.DecisionId == "advancement").Answers
            .Should().HaveCount(2);
        advancement = new FighterAdvancementFacts(
            1, advancement.Entries, classChoices, advancement.HitPointGains);
        var savedComposition = new CharacterComposition(withPriorDefense.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
        var character = Character.Create(Guid.NewGuid(), "Advancement", new(ruleset, binding, savedComposition));

        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        string originalJson;
        await using (var context = new CharactersContext(_options))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            originalJson = record.Composition;
            record.Revision.Should().Be(0);
        }

        using (var document = JsonDocument.Parse(originalJson))
        {
            var persisted = document.RootElement.GetProperty("Facts").GetProperty("Advancement");
            persisted.GetProperty("Version").GetInt32().Should().Be(1);
            persisted.GetProperty("Entries").GetArrayLength().Should().Be(1);
            persisted.GetProperty("ClassChoices").GetArrayLength().Should().Be(3);
            persisted.GetProperty("HitPointGains").GetArrayLength().Should().Be(7);
            persisted.GetProperty("HitPointGains")[0].GetProperty("Role").GetString().Should().Be("primary-starting");
            persisted.GetProperty("HitPointGains")[0].GetProperty("Method").GetString().Should().Be("starting");
            persisted.GetProperty("HitPointGains")[0].GetProperty("State").GetString().Should().Be("pending");
        }
        var canonicalEntry = advancement.Entries.Single();
        canonicalEntry.EntryId.Should().Be(Guid.Parse(canonicalEntry.EntryId).ToString("D"));
        advancement.ClassChoices.Should().OnlyContain(choice => choice.EntryId == canonicalEntry.EntryId);
        advancement.HitPointGains.Should().OnlyContain(gain =>
            gain.EntryId == canonicalEntry.EntryId
            && gain.GainId == Guid.Parse(gain.GainId).ToString("D"));

        var reopened = await Store(registry).GetAsync(character.Id, character.OwnerId, testContext.CancellationToken);
        reopened.Should().NotBeNull();
        var reopenedComposition = reopened!.Build!.Composition.Should().BeOfType<CharacterComposition>().Subject;
        var reopenedFacts = BuildRules.Facts(reopenedComposition);
        reopenedFacts.Advancement.Should().BeEquivalentTo(CurrentVersion(advancement));
        reopenedFacts.Choices.Should().BeEquivalentTo(facts.Choices);
        buildRules.Validate(reopenedComposition);
        lifecycle.ProjectHitPoints(reopenedFacts.Advancement!, null).MaximumHitPoints.Should().BeNull();
        lifecycle.RevalidateClassChoices(reopenedFacts.Advancement!).Should().OnlyContain(choice =>
            choice.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
            && choice.Reasons.Count > 0);

        await using (var unchanged = new CharactersContext(_options))
        {
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(originalJson);
            record.Revision.Should().Be(0);
        }

        var originalGainIds = advancement.HitPointGains.Select(gain => gain.GainId).ToArray();
        var originalChoices = advancement.ClassChoices.ToArray();
        var loweredAdvancement = lifecycle.SetFighterLevel(
            advancement, advancement.Entries[0].EntryId, 2, [], 2);
        loweredAdvancement.ClassChoices.Should().BeEquivalentTo(advancement.ClassChoices);
        loweredAdvancement.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        lifecycle.RevalidateClassChoices(loweredAdvancement).Should().OnlyContain(choice =>
            choice.State == FighterAdvancementLifecycle.ClassChoiceState.Dormant);
        var loweredComposition = new CharacterComposition(withPriorDefense.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, loweredAdvancement));
        var loweredJson = JsonSerializer.Serialize(loweredComposition);
        await SetPersistedComposition(character.Id, loweredJson);

        var reopenedLowered = await Store(registry).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        var reopenedLoweredFacts = BuildRules.Facts(reopenedLowered!.Build!.Composition).Advancement!;
        reopenedLoweredFacts.Should().BeEquivalentTo(CurrentVersion(loweredAdvancement));
        reopenedLoweredFacts.ClassChoices.Should().BeEquivalentTo(originalChoices);
        reopenedLoweredFacts.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        BuildRules.Facts(reopenedLowered!.Build.Composition).Choices.Should().BeEquivalentTo(facts.Choices);
        lifecycle.RevalidateClassChoices(reopenedLoweredFacts).Should().OnlyContain(choice =>
            choice.State == FighterAdvancementLifecycle.ClassChoiceState.Dormant);
        await using (var unchangedLowered = new CharactersContext(_options))
        {
            var record = await unchangedLowered.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(loweredJson);
            record.Revision.Should().Be(0);
        }

        var restoredAdvancement = lifecycle.SetFighterLevel(
            reopenedLoweredFacts, reopenedLoweredFacts.Entries[0].EntryId, 7, [], 2);
        restoredAdvancement.ClassChoices.Should().BeEquivalentTo(advancement.ClassChoices);
        restoredAdvancement.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        lifecycle.RevalidateClassChoices(restoredAdvancement).Should().OnlyContain(choice =>
            choice.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
            && choice.Reasons.Count > 0);
        var restoredComposition = new CharacterComposition(withPriorDefense.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, restoredAdvancement));
        var restoredJson = JsonSerializer.Serialize(restoredComposition);
        await SetPersistedComposition(character.Id, restoredJson);

        var reopenedRestored = await Store(registry).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        var reopenedRestoredFacts = BuildRules.Facts(reopenedRestored!.Build!.Composition).Advancement!;
        reopenedRestoredFacts.Should().BeEquivalentTo(CurrentVersion(restoredAdvancement));
        reopenedRestoredFacts.ClassChoices.Should().BeEquivalentTo(originalChoices);
        reopenedRestoredFacts.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        BuildRules.Facts(reopenedRestored.Build!.Composition).Choices.Should().BeEquivalentTo(facts.Choices);
        lifecycle.RevalidateClassChoices(reopenedRestoredFacts).Should().OnlyContain(choice =>
            choice.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
            && choice.Reasons.Count > 0);
        await using (var unchangedRestored = new CharactersContext(_options))
        {
            var record = await unchangedRestored.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(restoredJson);
            record.Revision.Should().Be(0);
        }

        foreach (var oldBinding in new[]
        {
            new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:default"),
            new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default")
        })
        {
            var oldCharacter = Character.Create(Guid.NewGuid(), "Old pin",
                new(ruleset, oldBinding, ruleset.Initialize(oldBinding)));
            await Store(registry).CreateAsync(oldCharacter, testContext.CancellationToken);
            await using var oldContext = new CharactersContext(_options);
            var oldRecord = await oldContext.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == oldCharacter.Id, testContext.CancellationToken);
            oldRecord.Composition.Should().NotContain("\"Advancement\"");
            var oldJson = oldRecord.Composition;
            var oldLoaded = await Store(registry).GetAsync(
                oldCharacter.Id, oldCharacter.OwnerId, testContext.CancellationToken);
            oldLoaded!.Build!.Content.Should().Be(oldBinding);
            var oldComposition = oldLoaded.Build.Composition.Should()
                .BeOfType<CharacterComposition>().Subject;
            oldComposition.Facts?.Advancement.Should().BeNull();
            (await oldContext.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == oldCharacter.Id, testContext.CancellationToken)).Composition.Should().Be(oldJson);

            var oldFactsWithAdvancement = new BuildFacts(
                facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement);
            var oldCompositionWithAdvancement = new CharacterComposition(
                oldComposition.Build, oldFactsWithAdvancement);
            var oldJsonWithAdvancement = JsonSerializer.Serialize(oldCompositionWithAdvancement);
            await SetPersistedComposition(oldCharacter.Id, oldJsonWithAdvancement);
            var loadOldWithExtension = () => Store(registry).GetAsync(
                oldCharacter.Id, oldCharacter.OwnerId, testContext.CancellationToken);
            await loadOldWithExtension.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
            await using (var oldExtensionUnchanged = new CharactersContext(_options))
            {
                var record = await oldExtensionUnchanged.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == oldCharacter.Id, testContext.CancellationToken);
                record.Composition.Should().Be(oldJsonWithAdvancement);
                record.Revision.Should().Be(0);
            }

            if (oldBinding.PackVersion == "0.2.0")
            {
                var explicitNull = JsonNode.Parse(oldJson)!.AsObject();
                explicitNull["Facts"]!["Advancement"] = null;
                var malformedOldJson = explicitNull.ToJsonString();
                await SetPersistedComposition(oldCharacter.Id, malformedOldJson);
                var loadMalformedOld = () => Store(registry).GetAsync(
                    oldCharacter.Id, oldCharacter.OwnerId, testContext.CancellationToken);
                await loadMalformedOld.Should().ThrowAsync<InvalidCharacterStateException>();

                await using var oldUnchanged = new CharactersContext(_options);
                var oldUnchangedRecord = await oldUnchanged.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == oldCharacter.Id, testContext.CancellationToken);
                oldUnchangedRecord.Composition.Should().Be(malformedOldJson);
                oldUnchangedRecord.Revision.Should().Be(0);
            }
        }
    }

    [TestMethod]
    public async Task UnrecognizedBindings_KeepStructuralValidationAndDoNotImplyPinSupport()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var exactF05 = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var f05Composition = ruleset.Initialize(exactF05);
        var unrecognizedBindings = new[]
        {
            new CharacterContentBinding("srd-5.2.1", "1.0.0", "srd521:character:default"),
            new CharacterContentBinding("srd-5.2.1-f05", "1.0.1", "srd521:character:default"),
            new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:other"),
            new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:other")
        };

        foreach (var binding in unrecognizedBindings)
        {
            var character = Character.Create(
                Guid.NewGuid(), "Unrecognized binding", new(ruleset, binding, f05Composition));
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
            BuildRules.Facts(reopened.Build.Composition).Advancement.Should()
                .BeEquivalentTo(CurrentVersion(FighterAdvancementFacts.Empty));

            await using var unchanged = new CharactersContext(_options);
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(originalJson);
            record.Composition.Should().Contain("\"Advancement\"");
            record.Revision.Should().Be(0);
        }
    }

    [TestMethod]
    public async Task F05Reconstitution_RejectsConflictingReferencesThroughBothStoresWithoutReadWrites()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var pack = ReadF05Pack();
        var buildRules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)buildRules.Initialize(binding);
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);

        const string entryId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
        var advancement = CreateFighterAdvancement(
            lifecycle,
            BuildRules.Facts(initialized).Advancement!,
            entryId,
            7,
            [
                new(
                    entryId,
                    ["srd521:class:fighter", "class-level:3"],
                    "subclass",
                    ["srd521:subclass:champion"]),
                new(
                    entryId,
                    ["srd521:class:fighter", "class-level:4"],
                    "advancement",
                    ["srd521:origin-feat:alert"]),
                new(
                    entryId,
                    ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"],
                    "fighting-style",
                    ["srd521:fighting-style:defense"])
            ],
            2);
        var validComposition = WithAdvancement(initialized, advancement);
        buildRules.Validate(validComposition);
        var validJson = JsonSerializer.Serialize(validComposition);

        static JsonObject FindChoice(JsonObject root, string pathLevel)
        {
            return root["Facts"]!["Advancement"]!["ClassChoices"]!.AsArray()
                .Single(choice => choice!["GrantPath"]!.AsArray()[^1]!.GetValue<string>() == pathLevel)!
                .AsObject();
        }

        var cases = new (string Name, int CurrentLevel, Action<JsonObject> Mutate)[]
        {
            ("Alert as subclass at an available level", 3, root =>
            {
                FindChoice(root, "class-level:3")["Answers"]![0] = "srd521:origin-feat:alert";
            }),
            ("Alert as subclass at a dormant level", 2, root =>
            {
                FindChoice(root, "class-level:3")["Answers"]![0] = "srd521:origin-feat:alert";
            }),
            ("wrong answer type at available Champion level 7", 7, root =>
            {
                FindChoice(root, "subclass-level:7")["Answers"]![0] = "srd521:origin-feat:alert";
            }),
            ("wrong answer type at dormant Champion level 7", 6, root =>
            {
                FindChoice(root, "subclass-level:7")["Answers"]![0] = "srd521:origin-feat:alert";
            }),
            ("wrong class identity", 7, root =>
            {
                root["Facts"]!["Advancement"]!["Entries"]![0]!["ClassElementId"] =
                    "srd521:class:not-fighter";
            }),
            ("wrong class grant occurrence", 7, root =>
            {
                root["Facts"]!["Advancement"]!["Entries"]![0]!["GrantOccurrence"] =
                    "srd521:character:default/other";
            }),
            ("wrong class order", 7, root =>
            {
                root["Facts"]!["Advancement"]!["Entries"]![0]!["Order"] = 1;
            }),
            ("unknown noncanonical class-level path", 7, root =>
            {
                FindChoice(root, "class-level:4")["GrantPath"]![1] = "class-level:04";
            }),
            ("undeclared class-level decision", 7, root =>
            {
                FindChoice(root, "class-level:4")["DecisionId"] = "unknown-decision";
            }),
            ("undeclared class-level grant", 7, root =>
            {
                FindChoice(root, "class-level:4")["GrantPath"]![1] = "class-level:5";
            }),
            ("unknown answer identity", 7, root =>
            {
                FindChoice(root, "class-level:4")["Answers"]![0] = "srd521:origin-feat:missing";
            })
        };

        foreach (var (name, currentLevel, mutate) in cases)
        {
            var character = Character.Create(
                Guid.NewGuid(), $"F05 reference conflict: {name}",
                new(ruleset, binding, validComposition));
            await Store(registry).CreateAsync(character, testContext.CancellationToken);
            var invalid = JsonNode.Parse(validJson)!.AsObject();
            invalid["Facts"]!["Advancement"]!["Entries"]![0]!["ClassLevel"] = currentLevel;
            mutate(invalid);
            var persisted = invalid.ToJsonString();
            await SetPersistedComposition(character.Id, persisted);

            foreach (var useEditStore in new[] { false, true })
            {
                var resolver = CreateF05Resolver();
                var read = () => ReadPersistedCharacterAsync(
                    registry, character, useEditStore, resolver);
                await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>(name);
                resolver.ResolutionCount.Should().Be(1, name);
                await AssertCompositionUnchangedAsync(character, persisted);
            }
        }
    }

    [TestMethod]
    public async Task F05Reconstitution_RetainsValidKnownButIneligibleIntentWithoutReadWritesThroughBothStores()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var pack = ReadF05Pack();
        var buildRules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)buildRules.Initialize(binding);
        var facts = BuildRules.Facts(initialized);
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);

        var rootClassSelection = $"{binding.CharacterElementId}/class";
        var withFighter = (CharacterComposition)buildRules.RecordChoice(
            initialized, rootClassSelection, ["srd521:class:fighter"]);
        var defenseSelection = buildRules.View(withFighter).Selections.Single(selection =>
            selection.CandidateResults.Any(candidate =>
                candidate.Element.Id == "srd521:fighting-style:defense"));
        var withPriorDefense = (CharacterComposition)buildRules.RecordChoice(
            withFighter, defenseSelection.Id, ["srd521:fighting-style:defense"]);
        const string entryId = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
        var advancement = CreateFighterAdvancement(
            lifecycle,
            facts.Advancement!,
            entryId,
            7,
            [
                new(
                    entryId,
                    ["srd521:class:fighter", "class-level:3"],
                    "subclass",
                    ["srd521:subclass:champion"]),
                new(
                    entryId,
                    ["srd521:class:fighter", "srd521:subclass:champion", "subclass-level:7"],
                    "fighting-style",
                    ["srd521:fighting-style:defense"])
            ],
            2);
        var activeComposition = WithAdvancement(withPriorDefense, advancement);
        buildRules.Validate(activeComposition);
        var character = Character.Create(
            Guid.NewGuid(), "Retained duplicate Defense intent", new(ruleset, binding, activeComposition));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        var gainEvidence = advancement.HitPointGains
            .Select(gain => (gain.GainId, gain.ClassLevel, gain.ConstitutionModifierAtGain, gain.AcceptedBase))
            .ToArray();
        var retainedChoices = advancement.ClassChoices.ToArray();

        async Task AssertReopensWithoutMutationAsync(
            FighterAdvancementFacts expectedAdvancement,
            string expectedComposition,
            FighterAdvancementLifecycle.ClassChoiceState expectedState)
        {
            foreach (var useEditStore in new[] { false, true })
            {
                var resolver = CreateF05Resolver();
                var reopened = await ReadPersistedCharacterAsync(
                    registry, character, useEditStore, resolver);
                reopened.Should().NotBeNull();
                resolver.ResolutionCount.Should().Be(1);

                var reopenedFacts = BuildRules.Facts(reopened!.Build!.Composition);
                reopenedFacts.Advancement.Should().BeEquivalentTo(CurrentVersion(expectedAdvancement));
                reopenedFacts.Choices[defenseSelection.Id].Should().Equal("srd521:fighting-style:defense");
                reopenedFacts.Advancement!.ClassChoices.Should().BeEquivalentTo(retainedChoices);
                reopenedFacts.Advancement.HitPointGains
                    .Select(gain => (
                        gain.GainId, gain.ClassLevel,
                        gain.ConstitutionModifierAtGain, gain.AcceptedBase))
                    .Should().Equal(gainEvidence);

                var levelSevenChoice = lifecycle.RevalidateClassChoices(reopenedFacts.Advancement!)
                    .Single(choice => choice.Choice.GrantPath[^1] == "subclass-level:7");
                levelSevenChoice.State.Should().Be(expectedState);
                levelSevenChoice.Choice.Answers.Should().Equal("srd521:fighting-style:defense");
                levelSevenChoice.ContributingAnswerIds.Should().BeEmpty();
                await AssertCompositionUnchangedAsync(character, expectedComposition);
            }
        }

        var activeJson = JsonSerializer.Serialize(activeComposition);
        await AssertReopensWithoutMutationAsync(
            advancement,
            activeJson,
            FighterAdvancementLifecycle.ClassChoiceState.Unverified);

        var lowered = lifecycle.SetFighterLevel(
            advancement, advancement.Entries.Single().EntryId, 2, [], 3);
        lowered.ClassChoices.Should().BeEquivalentTo(retainedChoices);
        lowered.HitPointGains.Select(gain => gain.GainId).Should()
            .Equal(advancement.HitPointGains.Select(gain => gain.GainId));
        var loweredComposition = WithAdvancement(withPriorDefense, lowered);
        var loweredJson = JsonSerializer.Serialize(loweredComposition);
        await SetPersistedComposition(character.Id, loweredJson);
        await AssertReopensWithoutMutationAsync(
            lowered, loweredJson, FighterAdvancementLifecycle.ClassChoiceState.Dormant);

        var restored = lifecycle.SetFighterLevel(
            lowered, lowered.Entries.Single().EntryId, 7, [], 3);
        restored.ClassChoices.Should().BeEquivalentTo(retainedChoices);
        restored.HitPointGains
            .Select(gain => (
                gain.GainId, gain.ClassLevel,
                gain.ConstitutionModifierAtGain, gain.AcceptedBase))
            .Should().Equal(gainEvidence);
        var restoredComposition = WithAdvancement(withPriorDefense, restored);
        var restoredJson = JsonSerializer.Serialize(restoredComposition);
        await SetPersistedComposition(character.Id, restoredJson);
        await AssertReopensWithoutMutationAsync(
            restored, restoredJson, FighterAdvancementLifecycle.ClassChoiceState.Unverified);
    }

    [TestMethod]
    public async Task F05Reconstitution_RejectsGapInDormantGainHistoryThroughBothStoresWithoutRepair()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var pack = ReadF05Pack();
        var buildRules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)buildRules.Initialize(binding);
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var entryId = Guid.NewGuid().ToString("D");
        var advancement = CreateFighterAdvancement(
            lifecycle, BuildRules.Facts(initialized).Advancement!, entryId, 3, [], null);
        var lowered = lifecycle.SetFighterLevel(
            advancement, advancement.Entries.Single().EntryId, 1, [], null);
        lowered.HitPointGains.Select(gain => gain.ClassLevel).Should().Equal(1, 2, 3);

        var missingIntermediateGain = new FighterAdvancementFacts(
            lowered.Version,
            lowered.Entries,
            lowered.ClassChoices,
            lowered.HitPointGains.Where(gain => gain.ClassLevel != 2).ToArray());
        var attemptRestore = () => lifecycle.SetFighterLevel(
            missingIntermediateGain, lowered.Entries.Single().EntryId, 3, [], null);
        attemptRestore.Should().Throw<InvalidSavedBuildCompositionException>();

        var validComposition = WithAdvancement(initialized, lowered);
        var character = Character.Create(
            Guid.NewGuid(), "Dormant history corruption", new(ruleset, binding, validComposition));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        var corruptJsonNode = JsonNode.Parse(JsonSerializer.Serialize(validComposition))!.AsObject();
        var gains = corruptJsonNode["Facts"]!["Advancement"]!["HitPointGains"]!.AsArray();
        var missingGainIndex = gains
            .Select((gain, index) => (gain, index))
            .Single(pair => pair.gain!["ClassLevel"]!.GetValue<int>() == 2)
            .index;
        gains.RemoveAt(missingGainIndex);
        var corruptJson = corruptJsonNode.ToJsonString();
        await SetPersistedComposition(character.Id, corruptJson);

        foreach (var useEditStore in new[] { false, true })
        {
            var read = () => ReadPersistedCharacterAsync(registry, character, useEditStore);
            await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
            await AssertCompositionUnchangedAsync(character, corruptJson);
        }
    }

    [TestMethod]
    public async Task F05Reconstitution_RetainsKnownOverCapacityAnswersAndSuppressesContributionThroughBothStores()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var pack = ReadF05Pack();
        var buildRules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)buildRules.Initialize(binding);
        var facts = BuildRules.Facts(initialized);
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);

        foreach (var useEditStore in new[] { false, true })
        {
            var entryId = Guid.NewGuid().ToString("D");
            var advancement = lifecycle.StartFighter(
                facts.Advancement!, Guid.Parse(entryId), "srd521:character:default/class", null);
            advancement = lifecycle.SetFighterLevel(
                advancement,
                entryId,
                4,
                Enumerable.Range(2, 3)
                    .Select(classLevel => new FighterAdvancementLifecycle.FixedGainIntent(
                        classLevel, FighterAdvancementFacts.HitPointGainMethod.Fixed))
                    .ToArray(),
                null);
            advancement = new FighterAdvancementFacts(
                advancement.Version,
                advancement.Entries,
                [
                    new FighterAdvancementFacts.ClassChoice(
                        entryId,
                        ["srd521:class:fighter", "class-level:4"],
                        "advancement",
                        ["srd521:origin-feat:alert", "srd521:origin-feat:savage-attacker"])
                ],
                advancement.HitPointGains);
            var composition = new CharacterComposition(initialized.Build, new BuildFacts(
                facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
            var character = Character.Create(
                Guid.NewGuid(), "Over-capacity retained answers", new(ruleset, binding, composition));
            await Store(registry).CreateAsync(character, testContext.CancellationToken);

            string original;
            await using (var beforeRead = new CharactersContext(_options))
            {
                original = (await beforeRead.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == character.Id, testContext.CancellationToken)).Composition;
            }

            var resolver = CreateF05Resolver();
            Character? reopened;
            if (useEditStore)
            {
                reopened = (await EditStore(registry, resolver).ReadAsync(
                    character.Id, character.OwnerId, testContext.CancellationToken))?.Character;
            }
            else
            {
                reopened = await Store(registry, resolver).GetAsync(
                    character.Id, character.OwnerId, testContext.CancellationToken);
            }

            resolver.ResolutionCount.Should().Be(1);
            var reopenedFacts = BuildRules.Facts(reopened!.Build!.Composition);
            reopenedFacts.Advancement.Should().BeEquivalentTo(CurrentVersion(advancement));
            var projection = lifecycle.RevalidateClassChoices(reopenedFacts.Advancement!).Should()
                .ContainSingle().Which;
            projection.State.Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Unverified);
            projection.Capacity.Should().BeEquivalentTo(
                new FighterAdvancementLifecycle.SelectionCapacityProjection(1, 2, 0, 1));
            projection.Reasons.Should().Contain(reason => reason.Contains(
                "declared count", StringComparison.Ordinal));
            projection.Choice.Answers.Should().Equal(
                "srd521:origin-feat:alert", "srd521:origin-feat:savage-attacker");
            projection.ContributingAnswerIds.Should().BeEmpty();

            await using var unchanged = new CharactersContext(_options);
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(original);
            record.Revision.Should().Be(0);
        }
    }

    [TestMethod]
    public async Task F05Reconstitution_MissingAndMismatchedRegisteredResolutionFailThroughBothStoresWithoutWrites()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var character = Character.Create(
            Guid.NewGuid(), "Registered resolution failure",
            new(ruleset, binding, ruleset.Initialize(binding)));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var original = await ReadPersistedCompositionAsync(character.Id);

        foreach (var fault in Enum.GetValues<ResolverFault>())
        {
            foreach (var useEditStore in new[] { false, true })
            {
                var resolver = new FaultInjectingPersistedCompositionContentValidatorResolver(
                    _productionResolver, fault);
                var read = () => ReadPersistedCharacterAsync(registry, character, useEditStore, resolver);
                await read.Should().ThrowAsync<CompositionContentValidatorConfigurationException>();
                resolver.ResolutionCount.Should().Be(1);
                await AssertCompositionUnchangedAsync(character, original);
            }
        }
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task F05Reconstitution_ThrowingProductionRegisteredProviderFailsThroughBothStoresWithoutWrites(string version)
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", version, "srd521:character:default");
        var character = Character.Create(
            Guid.NewGuid(), "Registered provider failure",
            new(ruleset, binding, ruleset.Initialize(binding)));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var original = await ReadPersistedCompositionAsync(character.Id);

        var registered = _capabilityServices.GetRequiredService<CharacterCapabilityRegistry>();
        var key = version == "1.0.0" ? F05CharacterAdvancementContent.Key
            : F05CharacterAdvancementContent.FighterSuccessorKey;
        var registeredProvider = registered.GetRequired(key);
        var expected = new InvalidSavedBuildCompositionException("Injected registered provider failure.");
        var throwingProvider = new ThrowingCapabilityProvider(registeredProvider, expected);
        using var providerServices = CreateCapabilityServices(throwingProvider, registered);
        var injectedRegistry = providerServices.GetRequiredService<CharacterCapabilityRegistry>();
        injectedRegistry.Keys.Should().BeEquivalentTo(registered.Keys);
        injectedRegistry.GetRequired(throwingProvider.Key).Should().BeSameAs(throwingProvider);
        var productionResolver = providerServices
            .GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        productionResolver.Should().BeSameAs(
            providerServices.GetRequiredService<CharacterCapabilityRegistry>());
        var resolver = new CountingPersistedCompositionContentValidatorResolver(productionResolver);

        foreach (var useEditStore in new[] { false, true })
        {
            var read = () => ReadPersistedCharacterAsync(registry, character, useEditStore, resolver);
            (await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>())
                .Which.Should().BeSameAs(expected);
            await AssertCompositionUnchangedAsync(character, original);
        }

        resolver.ResolutionCount.Should().Be(2);
        throwingProvider.ValidationCount.Should().Be(2);
    }

    [TestMethod]
    public async Task LegacyPins_BothStoresPreserveAbsentFactsAndRejectUnsupportedExtensionWithoutF05Resolution()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var advancement = FighterAdvancementFacts.Empty;
        var legacyBindings = new[]
        {
            new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:default"),
            new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default")
        };
        foreach (var binding in legacyBindings)
        {
            var initialized = (CharacterComposition)ruleset.Initialize(binding);
            var objectFactsComposition = new CharacterComposition(initialized.Build, BuildFacts.Empty);
            var withExtensionFacts = new BuildFacts(
                BuildFacts.Empty.Choices, BuildFacts.Empty.Inputs, BuildFacts.Empty.Receipts,
                BuildFacts.Empty.ArmorId, BuildFacts.Empty.WeaponId,
                BuildFacts.Empty.AbilityGeneration, BuildFacts.Empty.OptionOverrides,
                BuildFacts.Empty.SourceIds, advancement);
            var withExtension = new CharacterComposition(initialized.Build, withExtensionFacts);
            var absentObjectJson = JsonSerializer.Serialize(objectFactsComposition);
            var unsupportedExtensionJson = JsonSerializer.Serialize(withExtension);
            var explicitNullObject = JsonNode.Parse(absentObjectJson)!.AsObject();
            explicitNullObject["Facts"]!["Advancement"] = null;
            var explicitNullJson = explicitNullObject.ToJsonString();
            var cases = new (string Name, string Json, Type? Failure)[]
            {
                ("omitted Facts", """{"Build":{"Stage":"awaiting-choices"}}""", null),
                ("outer Facts null", """{"Build":{"Stage":"awaiting-choices"},"Facts":null}""", null),
                ("Facts object without Advancement", absentObjectJson, null),
                ("non-null Advancement", unsupportedExtensionJson, typeof(InvalidSavedBuildCompositionException)),
                ("explicit null Advancement", explicitNullJson, typeof(InvalidCharacterStateException))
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
                        else if (expectedFailure == typeof(InvalidSavedBuildCompositionException))
                        {
                            await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>(name);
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
                        else if (expectedFailure == typeof(InvalidSavedBuildCompositionException))
                        {
                            await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>(name);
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
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var valid = (CharacterComposition)inner.Initialize(binding);
        var facts = BuildRules.Facts(valid);
        var missingAdvancement = new CharacterComposition(valid.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds));

        var missing = () => new CharacterBuild(wrapper, binding, missingAdvancement);
        missing.Should().Throw<InvalidSavedBuildCompositionException>();

        wrapper.ThrowArgumentException();
        var injected = () => new CharacterBuild(wrapper, binding, valid);
        injected.Should().Throw<ArgumentException>()
            .WithMessage("Injected test Ruleset argument failure.");
        wrapper.RequiredValidatorKeys.Should().Equal(inner.RequiredValidatorKeys);
        wrapper.RequiredValidatorFor(binding).Should().Be(inner.RequiredValidatorFor(binding));
        wrapper.RequiredValidatorFor(new("srd-5.2.1", "0.2.0", "srd521:character:default"))
            .Should().BeNull();
    }

    [TestMethod]
    public async Task FailureInjectingRuleset_ForwardsRequiredPersistedContentValidation()
    {
        var ruleset = new FailureInjectingCharacterRuleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var initialized = (CharacterComposition)ruleset.Initialize(binding);
        var pack = ReadF05Pack();
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var advancement = lifecycle.StartFighter(
            BuildRules.Facts(initialized).Advancement!,
            Guid.Parse("98989898-9898-4989-8989-989898989898"),
            "srd521:character:default/class", null);
        advancement = new FighterAdvancementFacts(
            advancement.Version,
            advancement.Entries,
            [
                new FighterAdvancementFacts.ClassChoice(
                    advancement.Entries[0].EntryId,
                    ["srd521:class:fighter", "class-level:4"],
                    "advancement",
                    ["srd521:subclass:champion"])
            ],
            advancement.HitPointGains);
        var facts = BuildRules.Facts(initialized);
        var corrupt = new CharacterComposition(initialized.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
        var character = Character.Create(Guid.NewGuid(), "Wrapped Ruleset", new(ruleset, binding, corrupt));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        var json = JsonSerializer.Serialize(corrupt);
        await SetPersistedComposition(character.Id, json);

        var resolver = CreateF05Resolver();
        var read = () => Store(registry, resolver).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
        resolver.ResolutionCount.Should().Be(1);

        await using var unchanged = new CharactersContext(_options);
        var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == character.Id, testContext.CancellationToken);
        record.Composition.Should().Be(json);
        record.Revision.Should().Be(0);
    }

    [TestMethod]
    public async Task F05Reconstitution_RejectsMalformedFactsWithoutRepairingThePersistedPayload()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var pack = ReadF05Pack();
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var buildRules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)buildRules.Initialize(binding);
        var facts = BuildRules.Facts(initialized);
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var advancement = lifecycle.StartFighter(facts.Advancement!,
            Guid.Parse("66666666-6666-4666-8666-666666666666"), "srd521:character:default/class", null);
        advancement = lifecycle.SetFighterLevel(advancement, advancement.Entries[0].EntryId, 3,
            [
                new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)
            ], null);
        advancement = new FighterAdvancementFacts(1, advancement.Entries,
            [new(advancement.Entries[0].EntryId, ["srd521:class:fighter", "class-level:3"],
                "subclass", ["srd521:subclass:champion"])],
            advancement.HitPointGains);
        var saved = new CharacterComposition(initialized.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
        var character = Character.Create(Guid.NewGuid(), "Malformed probe", new(ruleset, binding, saved));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        string original;
        await using (var context = new CharactersContext(_options))
        {
            original = (await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken)).Composition;
        }

        var cases = new (string Name, Func<JsonObject, JsonObject> Mutate)[]
        {
            ("explicit null", root => { root["Facts"]!["Advancement"] = null; return root; }),
            ("missing advancement", root =>
            {
                root["Facts"]!.AsObject().Remove("Advancement");
                return root;
            }),
            ("missing facts", root =>
            {
                root.AsObject().Remove("Facts");
                return root;
            }),
            ("null facts", root => { root["Facts"] = null; return root; }),
            ("unknown version", root => { root["Facts"]!["Advancement"]!["Version"] = 99; return root; }),
            ("unknown member", root => { root["Facts"]!["Advancement"]!["Future"] = true; return root; }),
            ("null entries", root => { root["Facts"]!["Advancement"]!["Entries"] = null; return root; }),
            ("duplicate entry identity", root =>
            {
                var entries = root["Facts"]!["Advancement"]!["Entries"]!.AsArray();
                entries.Add(entries[0]!.DeepClone());
                return root;
            }),
            ("empty entry identity", root =>
            {
                var advancement = root["Facts"]!["Advancement"]!;
                var emptyId = Guid.Empty.ToString("D");
                advancement["Entries"]![0]!["EntryId"] = emptyId;
                foreach (var choice in advancement["ClassChoices"]!.AsArray())
                {
                    choice!["EntryId"] = emptyId;
                }

                foreach (var gain in advancement["HitPointGains"]!.AsArray())
                {
                    gain!["EntryId"] = emptyId;
                }

                return root;
            }),
            ("duplicate class answer key", root =>
            {
                var choices = root["Facts"]!["Advancement"]!["ClassChoices"]!.AsArray();
                choices.Add(choices[0]!.DeepClone());
                return root;
            }),
            ("duplicate gain key", root =>
            {
                var gains = root["Facts"]!["Advancement"]!["HitPointGains"]!.AsArray();
                gains.Add(gains[0]!.DeepClone());
                return root;
            }),
            ("empty gain identity", root =>
            {
                root["Facts"]!["Advancement"]!["HitPointGains"]![0]!["GainId"] = Guid.Empty.ToString("D");
                return root;
            }),
            ("case-equivalent duplicate gain identity", root =>
            {
                var gains = root["Facts"]!["Advancement"]!["HitPointGains"]!.AsArray();
                const string firstId = "abcdefab-cdef-4abc-8def-abcdefabcdef";
                gains[0]!["GainId"] = firstId;
                gains[1]!["GainId"] = firstId.ToUpperInvariant();
                return root;
            }),
            ("case-variant entry reference", root =>
            {
                var advancement = root["Facts"]!["Advancement"]!;
                const string entryId = "abcdefab-cdef-4abc-8def-abcdefabcdef";
                advancement["Entries"]![0]!["EntryId"] = entryId;
                foreach (var choice in advancement["ClassChoices"]!.AsArray())
                {
                    choice!["EntryId"] = entryId;
                }

                foreach (var gain in advancement["HitPointGains"]!.AsArray())
                {
                    gain!["EntryId"] = entryId;
                }

                advancement["HitPointGains"]![0]!["EntryId"] = entryId.ToUpperInvariant();
                return root;
            }),
            ("unknown method", root =>
            {
                root["Facts"]!["Advancement"]!["HitPointGains"]![0]!["Method"] = "rolled";
                return root;
            }),
            ("accepted state without accepted evidence", root =>
            {
                root["Facts"]!["Advancement"]!["HitPointGains"]![0]!["State"] = "accepted";
                return root;
            }),
            ("pending state with fabricated base", root =>
            {
                root["Facts"]!["Advancement"]!["HitPointGains"]![0]!["AcceptedBase"] = 99;
                return root;
            })
        };
        var duplicateMember = original.Replace(
            "\"Version\":1", "\"Version\":1,\"Version\":1", StringComparison.Ordinal);
        cases = [.. cases, ("duplicate JSON member", root =>
        {
            root["Facts"]!["Advancement"]!["Version"] = 1;
            return root;
        })];

        foreach (var (name, mutate) in cases)
        {
            var malformed = name == "duplicate JSON member"
                ? duplicateMember
                : mutate(JsonNode.Parse(original)!.AsObject()).ToJsonString();
            await SetPersistedComposition(character.Id, malformed);
            var load = () => Store(registry).GetAsync(
                character.Id, character.OwnerId, testContext.CancellationToken);
            await load.Should().ThrowAsync<InvalidCharacterStateException>(name);

            await using var unchanged = new CharactersContext(_options);
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(malformed, name);
            record.Revision.Should().Be(0, name);
        }

        var absentExtension = JsonNode.Parse(original)!.AsObject();
        absentExtension["Facts"]!.AsObject().Remove("Advancement");
        var absentJson = absentExtension.ToJsonString();
        await SetPersistedComposition(character.Id, absentJson);
        var loadWithoutFacts = () => Store(registry).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        await loadWithoutFacts.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
        await using var absentUnchanged = new CharactersContext(_options);
        var absentRecord = await absentUnchanged.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == character.Id, testContext.CancellationToken);
        absentRecord.Composition.Should().Be(absentJson);
        absentRecord.Revision.Should().Be(0);
    }

    [TestMethod]
    public async Task F05Reconstitution_RejectsOverflowingAcceptedGainWithoutRepairingPersistence()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var pack = ReadF05Pack();
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var buildRules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)buildRules.Initialize(binding);
        var facts = BuildRules.Facts(initialized);
        var lifecycle = new FighterAdvancementLifecycle(
            pack, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var entryId = Guid.Parse("77777777-7777-4777-8777-777777777777");
        var advancement = lifecycle.StartFighter(
            facts.Advancement!, entryId, "srd521:character:default/class", null);
        advancement = lifecycle.SetFighterLevel(
            advancement, entryId.ToString("D"), 2,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)], null);
        var composition = new CharacterComposition(initialized.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
        var character = Character.Create(
            Guid.NewGuid(), "Overflowing accepted gain", new(ruleset, binding, composition));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);

        string original;
        await using (var context = new CharactersContext(_options))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            original = record.Composition;
            record.Revision.Should().Be(0);
        }

        var corrupt = JsonNode.Parse(original)!.AsObject();
        var invalidGain = corrupt["Facts"]!["Advancement"]!["HitPointGains"]![0]!;
        invalidGain["RawInput"] = int.MaxValue;
        invalidGain["ConstitutionModifierAtGain"] = 10;
        invalidGain["AcceptedBase"] = int.MaxValue;
        invalidGain["State"] = "accepted";
        var corruptJson = corrupt.ToJsonString();
        await SetPersistedComposition(character.Id, corruptJson);

        var load = () => Store(registry).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        await load.Should().ThrowAsync<InvalidSavedBuildCompositionException>();

        await using var unchanged = new CharactersContext(_options);
        var unchangedRecord = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == character.Id, testContext.CancellationToken);
        unchangedRecord.Composition.Should().Be(corruptJson);
        unchangedRecord.Revision.Should().Be(0);
    }

    private async Task SetPersistedComposition(Guid characterId, string json)
    {
        await using var context = new CharactersContext(_options);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == characterId, testContext.CancellationToken);
        record.Composition = json;
        await context.SaveChangesAsync(testContext.CancellationToken);
    }

    private static ContentPack ReadF05Pack()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json")!;
        using var reader = new StreamReader(stream);
        var contentReader = new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
        var document = contentReader.Read(reader.ReadToEnd());
        return new ContentPackInterpreter().Interpret(document);
    }

    private CountingPersistedCompositionContentValidatorResolver CreateF05Resolver()
    {
        return new(_productionResolver);
    }

    private static ServiceProvider CreateCapabilityServices(
        ICharacterCapabilityProvider providerOverride, CharacterCapabilityRegistry registered)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ContentPackInterpreter>();
        services.AddSingleton<IRulesetContentInterpreter<ContentPack>>(provider =>
            provider.GetRequiredService<ContentPackInterpreter>());
        services.AddSingleton<IRulesetContentRegistration>(provider =>
            provider.GetRequiredService<ContentPackInterpreter>());
        services.AddSingleton<RulesetContentRegistry>();
        services.AddSingleton<ContentPackReader>();
        F05CharacterAdvancementContent.AddTo(services);
        services.RemoveAll<ICharacterCapabilityProvider>();
        foreach (var key in registered.Keys)
        {
            services.AddSingleton<ICharacterCapabilityProvider>(
                key == providerOverride.Key ? providerOverride : registered.GetRequired(key));
        }

        return services.BuildServiceProvider();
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

    private enum ResolverFault
    {
        MissingCapability,
        CompositionTypeMismatch
    }

    private sealed class FaultInjectingPersistedCompositionContentValidatorResolver(
        IPersistedCompositionContentValidatorResolver inner,
        ResolverFault fault) : IPersistedCompositionContentValidatorResolver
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
            return fault switch
            {
                ResolverFault.MissingCapability => inner.ResolveRequired(
                    new CharacterCapabilityKey(
                        key.RulesetId, key.PackId, key.PackVersion, key.CharacterElementId,
                        $"{key.CapabilityId}-missing", key.ContractVersion),
                    expectedCompositionType),
                ResolverFault.CompositionTypeMismatch => inner.ResolveRequired(key, typeof(object)),
                _ => throw new ArgumentOutOfRangeException(nameof(fault))
            };
        }
    }

    private sealed class ThrowingCapabilityProvider(
        ICharacterCapabilityProvider inner,
        Exception failure) : ICharacterCapabilityProvider, IContextualPersistedCompositionContentValidator
    {
        public CharacterCapabilityKey Key => inner.Key;
        public string ExpectedRawPackSha256 => inner.ExpectedRawPackSha256;
        public Type InterpreterType => inner.InterpreterType;
        public Type CompositionType => inner.CompositionType;
        public string AdapterId => inner.AdapterId;
        public ICharacterCompositionReconciler Reconciler => inner.Reconciler;
        public string? ValidatedRawPackSha256
            => ((IPersistedCompositionContentValidator)inner).ValidatedRawPackSha256;
        public int ValidationCount
        {
            get; private set;
        }

        public void ValidatePersistedComposition(ICharacterComposition composition)
        {
            ValidationCount++;
            throw failure;
        }

        public void ValidatePersistedComposition(ICharacterComposition composition, CharacterCompositionValidationContext context)
        {
            ValidationCount++;
            throw failure;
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

    private async Task<Character?> ReadPersistedCharacterAsync(
        CharacterRulesets registry,
        Character character,
        bool useEditStore,
        IPersistedCompositionContentValidatorResolver? resolver = null)
    {
        if (useEditStore)
        {
            return (await EditStore(registry, resolver).ReadAsync(
                character.Id, character.OwnerId, testContext.CancellationToken))?.Character;
        }

        return await Store(registry, resolver).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
    }

    private async Task AssertCompositionUnchangedAsync(Character character, string expectedComposition)
    {
        await using var context = new CharactersContext(_options);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == character.Id, testContext.CancellationToken);
        record.Composition.Should().Be(expectedComposition);
        record.Revision.Should().Be(0);
    }

    private async Task<string> ReadPersistedCompositionAsync(Guid characterId)
    {
        await using var context = new CharactersContext(_options);
        return (await context.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == characterId, testContext.CancellationToken)).Composition;
    }

    private static FighterAdvancementFacts CreateFighterAdvancement(
        FighterAdvancementLifecycle lifecycle,
        FighterAdvancementFacts emptyFacts,
        string entryId,
        int classLevel,
        IReadOnlyList<FighterAdvancementFacts.ClassChoice> classChoices,
        int? constitutionModifier)
    {
        var advancement = lifecycle.StartFighter(
            emptyFacts,
            Guid.Parse(entryId),
            "srd521:character:default/class",
            constitutionModifier);
        if (classLevel > 1)
        {
            advancement = lifecycle.SetFighterLevel(
                advancement,
                entryId,
                classLevel,
                Enumerable.Range(2, classLevel - 1)
                    .Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                        level, FighterAdvancementFacts.HitPointGainMethod.Fixed))
                    .ToArray(),
                constitutionModifier);
        }

        return new FighterAdvancementFacts(
            advancement.Version,
            advancement.Entries,
            classChoices,
            advancement.HitPointGains);
    }

    private static CharacterComposition WithAdvancement(
        CharacterComposition source,
        FighterAdvancementFacts advancement)
    {
        var facts = BuildRules.Facts(source);
        return new CharacterComposition(source.Build, new BuildFacts(
            facts.Choices,
            facts.Inputs,
            facts.Receipts,
            facts.ArmorId,
            facts.WeaponId,
            facts.AbilityGeneration,
            facts.OptionOverrides,
            facts.SourceIds,
            advancement));
    }

    private static FighterAdvancementFacts CurrentVersion(FighterAdvancementFacts facts)
    {
        return new(4, facts.Entries, facts.ClassChoices, facts.HitPointGains,
                facts.AbilityIncreases ?? Array.Empty<FighterAdvancementFacts.AbilityIncreaseDecision>());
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
