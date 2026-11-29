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

    private CharacterBuildStore Store(
        CharacterRulesets registry,
        IPersistedCompositionContentValidatorResolver? contentValidatorResolver = null)
        => new(new PooledDbContextFactory<CharactersContext>(_options), registry,
            contentValidatorResolver ?? CreateF05Resolver(), NullLogger<CharacterBuildStore>.Instance);

    private CharacterEditStore EditStore(
        CharacterRulesets registry,
        IPersistedCompositionContentValidatorResolver? contentValidatorResolver = null)
        => new(new PooledDbContextFactory<CharactersContext>(_options), registry,
            contentValidatorResolver ?? CreateF05Resolver(), NullLogger<CharacterEditStore>.Instance);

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
        var edits = EditStore(registry);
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
        reopenedFacts.Advancement.Should().BeEquivalentTo(advancement);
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
        reopenedLoweredFacts.Should().BeEquivalentTo(loweredAdvancement);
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
        reopenedRestoredFacts.Should().BeEquivalentTo(restoredAdvancement);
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
    public async Task F05Reconstitution_RejectsKnownWrongAnswerAtAvailableAndUnavailableLevelsThroughBothStores()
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

        foreach (var level in new[] { 2, 7 })
        foreach (var useEditStore in new[] { false, true })
        {
            var entryId = Guid.NewGuid().ToString("D");
            var advancement = lifecycle.StartFighter(
                BuildRules.Facts(initialized).Advancement!, Guid.Parse(entryId),
                "srd521:character:default/class", null);
            advancement = lifecycle.SetFighterLevel(
                advancement,
                entryId,
                level,
                Enumerable.Range(2, level - 1)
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
                        ["srd521:subclass:champion"])
                ],
                advancement.HitPointGains);
            var facts = BuildRules.Facts(initialized);
            var corruptComposition = new CharacterComposition(initialized.Build, new BuildFacts(
                facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
            var character = Character.Create(
                Guid.NewGuid(), $"Wrong F05 answer {level}", new(ruleset, binding, corruptComposition));
            await Store(registry).CreateAsync(character, testContext.CancellationToken);

            var persisted = JsonSerializer.Serialize(corruptComposition);
            await SetPersistedComposition(character.Id, persisted);
            var resolver = CreateF05Resolver();
            if (useEditStore)
            {
                var read = () => EditStore(registry, resolver).ReadAsync(
                    character.Id, character.OwnerId, testContext.CancellationToken);
                await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
            }
            else
            {
                var read = () => Store(registry, resolver).GetAsync(
                    character.Id, character.OwnerId, testContext.CancellationToken);
                await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
            }

            resolver.ResolutionCount.Should().Be(1);
            await using var unchanged = new CharactersContext(_options);
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(persisted);
            record.Revision.Should().Be(0);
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

        foreach (var useEditStore in new[] { false, true })
        {
            var entryId = Guid.NewGuid().ToString("D");
            var advancement = lifecycle.StartFighter(
                facts.Advancement!, Guid.Parse(entryId), "srd521:character:default/class", null);
            advancement = lifecycle.SetFighterLevel(
                advancement, entryId, 2,
                [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)], null);
            advancement = new FighterAdvancementFacts(
                advancement.Version,
                advancement.Entries,
                [
                    new FighterAdvancementFacts.ClassChoice(
                        entryId,
                        ["srd521:class:fighter", "class-level:4"],
                        "advancement",
                        ["srd521:origin-feat:alert"])
                ],
                advancement.HitPointGains);
            var composition = new CharacterComposition(initialized.Build, new BuildFacts(
                facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
            var character = Character.Create(
                Guid.NewGuid(), "Dormant retained Choice", new(ruleset, binding, composition));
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
            reopenedFacts.Advancement.Should().BeEquivalentTo(advancement);
            var projection = lifecycle.RevalidateClassChoices(reopenedFacts.Advancement!).Should()
                .ContainSingle().Which;
            projection.State.Should().Be(FighterAdvancementLifecycle.ClassChoiceState.Dormant);
            projection.Choice.Answers.Should().Equal("srd521:origin-feat:alert");
            projection.ContributingAnswerIds.Should().BeEmpty();

            await using var unchanged = new CharactersContext(_options);
            var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken);
            record.Composition.Should().Be(original);
            record.Revision.Should().Be(0);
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
            reopenedFacts.Advancement.Should().BeEquivalentTo(advancement);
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
    public async Task F05Reconstitution_ResolverFailureIsVisibleAndDoesNotMutatePersistence()
    {
        var ruleset = new Ruleset();
        var registry = new CharacterRulesets([ruleset]);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var composition = ruleset.Initialize(binding);
        var character = Character.Create(Guid.NewGuid(), "Resolver failure", new(ruleset, binding, composition));
        await Store(registry).CreateAsync(character, testContext.CancellationToken);
        string original;
        await using (var beforeRead = new CharactersContext(_options))
        {
            original = (await beforeRead.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == character.Id, testContext.CancellationToken)).Composition;
        }

        var expected = new CompositionContentValidatorConfigurationException("Injected resolver failure.");
        var resolver = new FailingPersistedCompositionContentValidatorResolver(expected);
        var read = () => Store(registry, resolver).GetAsync(
            character.Id, character.OwnerId, testContext.CancellationToken);
        (await read.Should().ThrowAsync<CompositionContentValidatorConfigurationException>())
            .Which.Should().BeSameAs(expected);
        resolver.ResolutionCount.Should().Be(1);

        await using var unchanged = new CharactersContext(_options);
        var record = await unchanged.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == character.Id, testContext.CancellationToken);
        record.Composition.Should().Be(original);
        record.Revision.Should().Be(0);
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

    private static TestPersistedCompositionContentValidatorResolver CreateF05Resolver()
    {
        var pack = ReadF05Pack();
        var key = new CharacterCapabilityKey(
            "DND5E5", "srd-5.2.1-f05", "1.0.0", "srd521:character:default",
            "character-advancement", 1);
        var advancement = pack.Elements["srd521:class:fighter"]
            .Property<FighterAdvancementProperty>()!;
        return new TestPersistedCompositionContentValidatorResolver(
            new CharacterAdvancementCapabilityProvider(
                key,
                "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D",
                advancement,
                pack));
    }

    private sealed class TestPersistedCompositionContentValidatorResolver(
        IPersistedCompositionContentValidator validator) : IPersistedCompositionContentValidatorResolver
    {
        public int ResolutionCount { get; private set; }

        public IPersistedCompositionContentValidator ResolveRequired(
            CharacterCapabilityKey key,
            Type expectedCompositionType)
        {
            ResolutionCount++;
            if (validator.Key != key || validator.CompositionType != expectedCompositionType
                || !StringComparer.Ordinal.Equals(
                    validator.ValidatedRawPackSha256, validator.ExpectedRawPackSha256))
            {
                throw new CompositionContentValidatorConfigurationException(
                    "The test resolver cannot resolve this exact validator binding.");
            }

            return validator;
        }
    }

    private sealed class FailingPersistedCompositionContentValidatorResolver(Exception failure)
        : IPersistedCompositionContentValidatorResolver
    {
        public int ResolutionCount { get; private set; }

        public IPersistedCompositionContentValidator ResolveRequired(
            CharacterCapabilityKey key,
            Type expectedCompositionType)
        {
            ResolutionCount++;
            throw failure;
        }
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
