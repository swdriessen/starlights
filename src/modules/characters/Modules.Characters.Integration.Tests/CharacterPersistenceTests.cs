using System.Data.Common;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Integration.Tests.Fixtures;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.Core.Content;
using System.Text.Json.Nodes;
using Starlights.RuleSets.TEST;

[assembly: DoNotParallelize]

namespace Starlights.Modules.Characters.Integration.Tests;

[TestClass]
public sealed class CharacterPersistenceTests(TestContext testContext)
{
    private string _directory = null!;
    private DbContextOptions<CharactersContext> _options = null!;
    private readonly FailingInsertInterceptor _failure = new();

    [TestInitialize]
    public async Task Initialize()
    {
        _directory = CharacterTestStorage.CreateDirectory("CharacterPersistence");
        _options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(_directory, "characters.db")};Pooling=False")
            .AddInterceptors(_failure).Options;
        await using var context = new CharactersContext(_options);
        await context.Database.EnsureCreatedAsync(testContext.CancellationToken);
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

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
                loaded.Build.Composition.Should().BeOfType<TestCharacterComposition>().Which.Marker.Should().Be("initialized-by-test");
            else
                loaded.Build.Composition.Should().BeOfType<CharacterComposition>().Which.Build.Stage.Should().Be("awaiting-choices");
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

    private CharacterBuildStore Store(CharacterRulesets registry)
        => new(new PooledDbContextFactory<CharactersContext>(_options), registry, NullLogger<CharacterBuildStore>.Instance);

    [TestMethod]
    public async Task AcceptedFactsAndPendingReceipt_WhenPersistenceFails_RollBackTogether()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var content = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var owner = Guid.NewGuid();
        var root = Character.Create(owner, "Before", new(ruleset, content, ruleset.Initialize(content)));
        root.EnsureNavigation("concept");
        await Store(registry).CreateAsync(root, testContext.CancellationToken);
        root.Rename("Unsaved");
        var edits = new CharacterEditStore(new PooledDbContextFactory<CharactersContext>(_options), registry, NullLogger<CharacterEditStore>.Instance);
        _failure.FailNextInsert = true;
        var save = () => edits.AcceptAsync(root, 0, Guid.NewGuid(), "fingerprint", testContext.CancellationToken);
        await save.Should().ThrowAsync<DbUpdateException>();
        var saved = await edits.ReadAsync(root.Id, owner, testContext.CancellationToken);
        saved!.Character.Name.Should().Be("Before");
        saved.Revision.Should().Be(0);
        saved.Status.Should().Be("ready");
        await using var context = new CharactersContext(_options);
        (await context.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(0);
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
            .BeEquivalentTo(FighterAdvancementFacts.Empty);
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
        var advancement = lifecycle.StartFighter(facts.Advancement!,
            Guid.Parse("55555555-5555-4555-8555-555555555555"), "srd521:character:default/class", null);
        advancement = lifecycle.SetFighterLevel(advancement, advancement.Entries[0].EntryId, 3,
            [
                new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)
            ], null);
        var classChoice = new FighterAdvancementFacts.ClassChoice(
            advancement.Entries[0].EntryId,
            ["srd521:class:fighter", "class-level:3"],
            "subclass",
            ["srd521:subclass:champion"]);
        advancement = new FighterAdvancementFacts(
            1, advancement.Entries, [classChoice], advancement.HitPointGains);
        var savedComposition = new CharacterComposition(initialized.Build, new BuildFacts(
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
            persisted.GetProperty("ClassChoices").GetArrayLength().Should().Be(1);
            persisted.GetProperty("HitPointGains").GetArrayLength().Should().Be(3);
            persisted.GetProperty("HitPointGains")[0].GetProperty("Role").GetString().Should().Be("primary-starting");
            persisted.GetProperty("HitPointGains")[0].GetProperty("Method").GetString().Should().Be("starting");
            persisted.GetProperty("HitPointGains")[0].GetProperty("State").GetString().Should().Be("pending");
        }

        var reopened = await Store(registry).GetAsync(character.Id, character.OwnerId, testContext.CancellationToken);
        reopened.Should().NotBeNull();
        var reopenedComposition = reopened!.Build!.Composition.Should().BeOfType<CharacterComposition>().Subject;
        var reopenedFacts = BuildRules.Facts(reopenedComposition);
        reopenedFacts.Advancement.Should().BeEquivalentTo(advancement);
        buildRules.Validate(reopenedComposition);
        lifecycle.ProjectHitPoints(reopenedFacts.Advancement!, null).MaximumHitPoints.Should().BeNull();

        await using (var unchanged = new CharactersContext(_options))
        {
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(originalJson);
            record.Revision.Should().Be(0);
        }

        var originalGainIds = advancement.HitPointGains.Select(gain => gain.GainId).ToArray();
        var originalChoice = advancement.ClassChoices.Single();
        var loweredAdvancement = lifecycle.SetFighterLevel(
            advancement, advancement.Entries[0].EntryId, 2, [], 2);
        loweredAdvancement.ClassChoices.Should().BeEquivalentTo(advancement.ClassChoices);
        loweredAdvancement.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        lifecycle.RevalidateClassChoices(loweredAdvancement).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);
        var loweredComposition = new CharacterComposition(initialized.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, loweredAdvancement));
        var loweredJson = JsonSerializer.Serialize(loweredComposition);
        await SetPersistedComposition(character.Id, loweredJson);

        var reopenedLowered = await Store(registry).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        var reopenedLoweredFacts = BuildRules.Facts(reopenedLowered!.Build!.Composition).Advancement!;
        reopenedLoweredFacts.Should().BeEquivalentTo(loweredAdvancement);
        reopenedLoweredFacts.ClassChoices.Single().Should().BeEquivalentTo(originalChoice);
        reopenedLoweredFacts.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        lifecycle.RevalidateClassChoices(reopenedLoweredFacts).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);
        await using (var unchangedLowered = new CharactersContext(_options))
        {
            var record = await unchangedLowered.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(loweredJson);
            record.Revision.Should().Be(0);
        }

        var restoredAdvancement = lifecycle.SetFighterLevel(
            reopenedLoweredFacts, reopenedLoweredFacts.Entries[0].EntryId, 3, [], 2);
        restoredAdvancement.ClassChoices.Should().BeEquivalentTo(advancement.ClassChoices);
        restoredAdvancement.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        lifecycle.RevalidateClassChoices(restoredAdvancement).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Active);
        var restoredComposition = new CharacterComposition(initialized.Build, new BuildFacts(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, restoredAdvancement));
        var restoredJson = JsonSerializer.Serialize(restoredComposition);
        await SetPersistedComposition(character.Id, restoredJson);

        var reopenedRestored = await Store(registry).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        var reopenedRestoredFacts = BuildRules.Facts(reopenedRestored!.Build!.Composition).Advancement!;
        reopenedRestoredFacts.Should().BeEquivalentTo(restoredAdvancement);
        reopenedRestoredFacts.ClassChoices.Single().Should().BeEquivalentTo(originalChoice);
        reopenedRestoredFacts.HitPointGains.Select(gain => gain.GainId).Should().Equal(originalGainIds);
        lifecycle.RevalidateClassChoices(reopenedRestoredFacts).Single().State
            .Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Active);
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
                .BeEquivalentTo(FighterAdvancementFacts.Empty);

            await using var unchanged = new CharactersContext(_options);
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(originalJson);
            record.Composition.Should().Contain("\"Advancement\"");
            record.Revision.Should().Be(0);
        }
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

    private sealed class FailingInsertInterceptor : DbCommandInterceptor
    {
        public bool FailNextInsert { get; set; }
        public int InsertsObserved { get; private set; }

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
