using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Computation;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using System.Diagnostics;
using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class AuthoredWeaponAuthorityTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void RequestContributionCachePreservesExpressionAndSourceAndUsesCurrentResolver()
    {
        // arrange
        using var scope = BuildViewRequestCache.Begin();

        // act
        var first = CompileContribution("strength.score", "base.score + 1", "first");

        // assert
        CompileContribution("strength.score", "base.score + 1", "first").Should().BeSameAs(first);
        first.Evaluate(_ => 10).Should().Be(11);
        first.Evaluate(_ => null).Should().BeNull();
        CompileContribution("strength.score", "base.score + 2", "first").Evaluate(_ => 10).Should().Be(12);
        CompileContribution("strength.score", "base.score + 1", "second").Source.Should().Be("second");
        CompileContribution("dexterity.score", "base.score + 1", "first").Output.Should().Be("dexterity.score");
    }

    [TestMethod]
    public void RequestContributionCacheRestoresNestedScopesAndDoesNotOutliveRequests()
    {
        // arrange
        CompiledStatisticContribution first;

        // act
        using (BuildViewRequestCache.Begin())
        {
            first = CompileContribution("strength.score", "base.score + 1", "first");
            using (BuildViewRequestCache.Begin())
            {
                CompileContribution("strength.score", "base.score + 1", "first").Should().NotBeSameAs(first);
            }
            CompileContribution("strength.score", "base.score + 1", "first").Should().BeSameAs(first);
        }

        // assert
        CompileContribution("strength.score", "base.score + 1", "first").Should().NotBeSameAs(first);
    }

    private static CompiledStatisticContribution CompileContribution(string target, string value, string source)
    {
        return BuildViewRequestCache.GetOrCreateContribution(target, value, source, () =>
        {
            var expression = NumericExpression.Parse(value);
            return new(target, source, NumericExpression.References(value),
                read => expression.Evaluate(reference => read(reference)));
        });
    }

    [TestMethod]
    public void WeaponRequestViewCacheIsScopedToTheExactRulesAndComposition()
    {
        // arrange
        var (pack, rules, composition) = Fixture("srd521:fighter-package:b", "srd521:fighting-style:archery");
        var otherRules = new BuildRules(pack, rules.Content);

        // act
        BuildView first;
        using (BuildViewRequestCache.Begin())
        {
            first = rules.View(composition);
            rules.View(composition).Should().BeSameAs(first);
            var roundTrip = JsonSerializer.Deserialize<CharacterComposition>(
                JsonSerializer.Serialize((CharacterComposition)composition))!;
            rules.View(roundTrip).Should().BeSameAs(first);
            otherRules.View(composition).Should().NotBeSameAs(first);
            var changed = rules.AssignAbilities(composition, new Dictionary<string, int>
            {
                ["strength"] = 14, ["dexterity"] = 13, ["constitution"] = 15,
                ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
            });
            var updated = rules.View(changed);
            updated.Should().NotBeSameAs(first);
            updated.Abilities.Single(item => item.Id == "strength").Score.Should().Be(14);
            using (BuildViewRequestCache.Begin())
            {
                rules.View(composition).Should().NotBeSameAs(first);
            }
            rules.View(composition).Should().BeSameAs(first);
        }

        // assert
        rules.View(composition).Should().NotBeSameAs(first);
    }

    [TestMethod]
    public void WeaponProjectionAndEditAtHigherLevelPreserveAllocation()
    {
        // arrange
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        const string root = "srd521:character:authored-fighter";
        const string fighter = root + "/class/srd521:class:fighter";
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version, root, "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key], [key.Content], [key.Content]));
        var mechanics = DndMechanicRegistry.CreateDefault();
        var rules = new BuildRules(pack, key.Content, policy, mechanics);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy, mechanics);
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Weapon timing", new CharacterBuild(policy, key.Content, rules.Initialize(key.Content)));
        long revision = 0;
        EditAcceptanceCandidate Next()
        {
            return EditAcceptanceCandidate.Create(Guid.NewGuid(), revision++);
        }
        Character RoundTrip(Character source)
        {
            var composition = policy.DeserializePersistedComposition(
                JsonSerializer.Serialize((CharacterComposition)source.Build!.Composition));
            provider.ValidatePersistedComposition(composition);
            return Character.Reconstitute(source.Id, owner, source.Name, new CharacterBuild(policy, key.Content, composition));
        }
        character.ChangeAbilityGeneration(rules, "physical-dice", false, Next(), provider);
        character = RoundTrip(character);
        character.AssignAbilityScores(rules, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 13, ["constitution"] = 15,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        }, Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, root + "/class", ["srd521:class:fighter"], Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, fighter + "/equipment", ["srd521:fighter-package:b"], Next(), provider);
        character = RoundTrip(character);
        character.ClaimEquipment(rules, fighter + "/equipment", Next(), provider);
        var levelOne = character.Build!.Composition;
        var entry = BuildRules.Facts(levelOne).AuthoredAdvancement!.Entries.Single();
        var levelTen = provider.Apply(levelOne, new AuthoredLevelCommand(entry.EntryId, 10,
            Enumerable.Range(2, 9).Select(level => new AuthoredGainIntent(level, "fixed", 6)).ToArray()));
        foreach (var (suffix, answers) in new (string Suffix, string[] Answers)[]
        {
            ("/skills", ["srd521:skill:athletics", "srd521:skill:perception"]),
            ("/weapon-masteries", ["srd521:mastery:spear", "srd521:mastery:maul",
                "srd521:mastery:greatclub", "srd521:mastery:flail"]),
            ("/fighting-style", ["srd521:fighting-style:defense"]),
            ("/subclass", ["srd521:subclass:champion"]),
            ("/feat-4", ["srd521:general-feat:ability-score-improvement"]),
            ("/feat-6", ["srd521:general-feat:ability-score-improvement"]),
            ("/additional-style", ["srd521:fighting-style:great-weapon-fighting"]),
        })
        {
            var selection = rules.View(levelTen).Selections.Single(item => item.Id.EndsWith(suffix, StringComparison.Ordinal));
            TestContext.WriteLine($"Setting {suffix}: {string.Join(", ", answers)}");
            levelTen = rules.RecordChoice(levelTen, selection.Id, answers);
        }
        foreach (var decision in provider.ReadNumericFeatDecisions(levelTen))
        {
            levelTen = provider.Apply(levelTen, new NumericFeatDecisionCommand(decision.DecisionId,
                [new("srd521:ability:strength", 2)]));
        }
        var bow = BuildRules.Facts(levelTen).Receipts.Single().Items
            .Single(item => item.ElementId == "srd521:item:longbow");
        var command = new WeaponAllocationCommand(new WeaponAllocationFacts(1,
            [new(bow.Id, "ranged", ["left-hand", "right-hand"])]));

        // act
        var watch = Stopwatch.StartNew();
        _ = provider.ReadWeapons(levelOne);
        var levelOneRead = watch.Elapsed;
        watch.Restart();
        _ = provider.ReadWeapons(levelTen);
        var levelTenRead = watch.Elapsed;
        watch.Restart();
        var candidate = provider.Apply(levelTen, command);
        var levelTenEdit = watch.Elapsed;
        TestContext.WriteLine($"Weapon projection: level 1 {levelOneRead.TotalMilliseconds:F0} ms; "
            + $"level 10 {levelTenRead.TotalMilliseconds:F0} ms; level 10 allocation edit {levelTenEdit.TotalMilliseconds:F0} ms.");

        // assert
        provider.ReadWeapons(candidate).Allocations.Should().ContainSingle(item => item.Valid && item.OwnedItemId == bow.Id);
    }

    [TestMethod]
    public void AggregateWeaponEditSurvivesPersistenceAndUnrelatedEdits()
    {
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        const string root = "srd521:character:authored-fighter";
        const string fighter = root + "/class/srd521:class:fighter";
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version, root, "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key], [key.Content], [key.Content]));
        var mechanics = DndMechanicRegistry.CreateDefault();
        var rules = new BuildRules(pack, key.Content, policy, mechanics);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy, mechanics);
        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Weapon test", new CharacterBuild(policy, key.Content, rules.Initialize(key.Content)));
        long revision = 0;
        EditAcceptanceCandidate Next()
        {
            return EditAcceptanceCandidate.Create(Guid.NewGuid(), revision++);
        }
        Character RoundTrip(Character source)
        {
            var composition = policy.DeserializePersistedComposition(
                JsonSerializer.Serialize((CharacterComposition)source.Build!.Composition));
            provider.ValidatePersistedComposition(composition);
            return Character.Reconstitute(source.Id, owner, source.Name, new CharacterBuild(policy, key.Content, composition));
        }
        character.ChangeAbilityGeneration(rules, "physical-dice", false, Next(), provider);
        character = RoundTrip(character);
        character.AssignAbilityScores(rules, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 13, ["constitution"] = 15,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        }, Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, root + "/class", ["srd521:class:fighter"], Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, fighter + "/fighting-style", ["srd521:fighting-style:archery"], Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, fighter + "/equipment", ["srd521:fighter-package:b"], Next(), provider);
        character = RoundTrip(character);
        character.ClaimEquipment(rules, fighter + "/equipment", Next(), provider);
        character = RoundTrip(character);
        var bow = BuildRules.Facts(character.Build!.Composition).Receipts.Single().Items
            .Single(item => item.ElementId == "srd521:item:longbow");
        var weapon = new WeaponAllocationFacts(1, [new(bow.Id, "ranged", ["right-hand", "left-hand"])]);
        var before = character.Build.Composition;
        var candidate = provider.Apply(before, new WeaponAllocationCommand(weapon));
        var context = CharacterCompositionValidationContext.Tentative(character.Id.Value, owner, "DND5E5", key.Content,
            pack.RawPackSha256, EditAcceptanceCandidate.Create(Guid.NewGuid(), revision), false);
        var claim = provider.ValidateTransactionOperation(before, candidate, context,
            CharacterOperationEvidencePhase.DirectCandidate, AuthoredAdvancementCapabilityProvider.WeaponOperationKind);
        claim.Should().NotBeNull();
        claim!.Value.GetRawText().Should().Be(JsonSerializer.Serialize(weapon));
        var noOpClaim = provider.ValidateTransactionOperation(before, before, context,
            CharacterOperationEvidencePhase.DirectCandidate, AuthoredAdvancementCapabilityProvider.WeaponOperationKind);
        noOpClaim.Should().NotBeNull();
        noOpClaim!.Value.GetRawText().Should().NotBe(claim.Value.GetRawText());
        Action unrelated = () => provider.ValidateTransactionOperation(before, candidate, context,
            CharacterOperationEvidencePhase.DirectCandidate, "some-other-operation");
        unrelated.Should().Throw<InvalidSavedBuildCompositionException>();
        Action confirmation = () => provider.ValidateTransactionOperation(before, candidate, context,
            CharacterOperationEvidencePhase.ConfirmCandidate, AuthoredAdvancementCapabilityProvider.WeaponOperationKind);
        confirmation.Should().Throw<InvalidSavedBuildCompositionException>();
        var candidateFacts = BuildRules.Facts(candidate);
        var compound = new CharacterComposition(((CharacterComposition)candidate).Build,
            new BuildFacts(candidateFacts.Choices, candidateFacts.Inputs, candidateFacts.Receipts, "forged",
                candidateFacts.WeaponId, candidateFacts.AbilityGeneration, candidateFacts.OptionOverrides,
                candidateFacts.SourceIds, candidateFacts.WeaponAllocations)
            { AuthoredAdvancement = candidateFacts.AuthoredAdvancement, FeatAbilityDecisions = candidateFacts.FeatAbilityDecisions });
        Action mixed = () => provider.ValidateTransactionOperation(before, compound, context,
            CharacterOperationEvidencePhase.DirectCandidate, AuthoredAdvancementCapabilityProvider.WeaponOperationKind);
        mixed.Should().Throw<InvalidSavedBuildCompositionException>();
        var invalid = new CharacterComposition(((CharacterComposition)before).Build,
            BuildRules.Facts(before) with { WeaponAllocations = new(1, [new("missing", "melee", ["left-hand"])]) });
        Action badItem = () => provider.ValidateTransactionOperation(before, invalid, context,
            CharacterOperationEvidencePhase.DirectCandidate, AuthoredAdvancementCapabilityProvider.WeaponOperationKind);
        badItem.Should().Throw<InvalidSavedBuildCompositionException>();
        var creation = CharacterCompositionValidationContext.Persisted(character.Id.Value, owner, "DND5E5",
            key.Content, 0, pack.RawPackSha256);
        Action nonemptyCreation = () => provider.ValidatePersistedComposition(candidate, creation);
        nonemptyCreation.Should().Throw<InvalidSavedBuildCompositionException>();
        character.ApplyCompositionEdit(rules, provider, new WeaponAllocationCommand(weapon), Next(), provider);
        provider.ReadWeapons(character.Build!.Composition).Attacks.Single().ToHit.Should().Be(5);

        character = RoundTrip(character);
        character.RecordChoice(rules, fighter + "/fighting-style", [], Next(), provider);
        var after = provider.ReadWeapons(character.Build!.Composition);
        after.Allocations.Should().ContainSingle(item => item.Valid && item.OwnedItemId == bow.Id);
        after.Attacks.Single().ToHit.Should().Be(3);
        character = RoundTrip(character);
        character.ApplyCompositionEdit(rules, provider, new WeaponAllocationCommand(new WeaponAllocationFacts(1, [])),
            Next(), provider);
        provider.ReadWeapons(character.Build!.Composition).Attacks.Should().BeEmpty();
    }

    [TestMethod]
    public void SyntheticPackUsesConfiguredWeaponPolicyAndProducesOperationEvidence()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(ReadSyntheticCandidate()));
        pack.PackId.Should().Be("synthetic-weapon-content");
        const string root = "synthetic:character:builder";
        pack.ValidateWeaponAllocationContent(root);
        const string classId = "synthetic:class:guardian";
        const string classOccurrence = root + "/class/" + classId;
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version, root,
            "character-advancement", 2);
        var duplicate = () => new AuthoredCapabilityKeys([key], null, [key.Content, key.Content]);
        var unregistered = () => new AuthoredCapabilityKeys([key], null,
            [new CharacterContentBinding(pack.PackId, "1.9.0", root)]);
        duplicate.Should().Throw<InvalidOperationException>();
        unregistered.Should().Throw<InvalidOperationException>();

        var derived = AuthoredContentCapabilities.Derive(pack, key.Content);
        derived.WeaponAllocations.Should().BeTrue();
        var policy = new Ruleset(new AuthoredCapabilityKeys([key],
            derived.NumericFeats ? [key.Content] : [], [key.Content]));
        var mechanics = DndMechanicRegistry.CreateDefault();
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy, mechanics);
        provider.SupportsWeaponAllocations.Should().BeTrue();
        var rules = new BuildRules(pack, key.Content, policy, mechanics);
        var initial = (CharacterComposition)rules.Initialize(key.Content);
        BuildRules.Facts(initial).WeaponAllocations.Should().BeEquivalentTo(new WeaponAllocationFacts(1, []));

        var absentPolicy = new Ruleset(new AuthoredCapabilityKeys([key]));
        absentPolicy.SupportsWeaponAllocations(key.Content).Should().BeFalse();
        BuildRules.Facts(new BuildRules(pack, key.Content, absentPolicy).Initialize(key.Content))
            .WeaponAllocations.Should().BeNull();
        var wrongPolicy = new Ruleset(new AuthoredCapabilityKeys([]));
        Action unregisteredProvider = () => new AuthoredAdvancementCapabilityProvider(
            key, pack.RawPackSha256, pack, wrongPolicy, mechanics);
        unregisteredProvider.Should().Throw<InvalidOperationException>();
        Action untrustedDigest = () => new AuthoredAdvancementCapabilityProvider(
            key, new string('0', 64), pack, policy, mechanics);
        untrustedDigest.Should().Throw<InvalidOperationException>();

        var owner = Guid.NewGuid();
        var character = Character.Create(owner, "Synthetic authority",
            new CharacterBuild(policy, key.Content, initial));
        long revision = 0;
        EditAcceptanceCandidate Next()
        {
            return EditAcceptanceCandidate.Create(Guid.NewGuid(), revision++);
        }
        Character RoundTrip(Character source)
        {
            var composition = policy.DeserializePersistedComposition(
                JsonSerializer.Serialize((CharacterComposition)source.Build!.Composition));
            provider.ValidatePersistedComposition(composition);
            return Character.Reconstitute(source.Id, owner, source.Name,
                new CharacterBuild(policy, key.Content, composition));
        }

        // act
        character.ChangeAbilityGeneration(rules, "physical-dice", false, Next(), provider);
        character = RoundTrip(character);
        character.AssignAbilityScores(rules, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 13, ["constitution"] = 15,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        }, Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, root + "/class", [classId], Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, classOccurrence + "/fighting-style", ["srd521:fighting-style:archery"],
            Next(), provider);
        character = RoundTrip(character);
        character.RecordChoice(rules, classOccurrence + "/equipment", ["srd521:fighter-package:b"], Next(), provider);
        character = RoundTrip(character);
        character.ClaimEquipment(rules, classOccurrence + "/equipment", Next(), provider);
        character = RoundTrip(character);
        var before = character.Build!.Composition;
        var bow = BuildRules.Facts(before).Receipts.Single().Items
            .Single(item => item.ElementId == "srd521:item:longbow");
        Action bypass = () => rules.Equip(before, null, bow.Id);
        bypass.Should().Throw<CharacterDependencyUnavailableException>();
        var allocations = new WeaponAllocationFacts(1,
            [new(bow.Id, "ranged", ["left-hand", "right-hand"])]);
        var candidate = provider.Apply(before, new WeaponAllocationCommand(allocations));
        var context = CharacterCompositionValidationContext.Tentative(character.Id.Value, owner,
            "DND5E5", key.Content, pack.RawPackSha256, EditAcceptanceCandidate.Create(Guid.NewGuid(), revision), false);
        var evidence = provider.ValidateTransactionOperation(before, candidate, context,
            CharacterOperationEvidencePhase.DirectCandidate, AuthoredAdvancementCapabilityProvider.WeaponOperationKind);

        // assert
        evidence.Should().NotBeNull();
        evidence!.Value.GetRawText().Should().Be(JsonSerializer.Serialize(allocations));
        provider.ReadWeapons(candidate).Allocations.Should().ContainSingle(item => item.Valid);
    }

    [TestMethod]
    public void BowUsesQualifiedProficiencyAndArcheryAndRequiresAmmunition()
    {
        var (pack, rules, composition) = Fixture("srd521:fighter-package:b", "srd521:fighting-style:archery");
        var facts = BuildRules.Facts(composition);
        var bow = facts.Receipts.Single().Items.Single(item => item.ElementId == "srd521:item:longbow");
        facts = facts with { WeaponAllocations = new(1, [new(bow.Id, "ranged", ["left-hand", "right-hand"])]) };
        var state = new CharacterComposition(((CharacterComposition)composition).Build, facts);
        var result = AuthoredWeaponAuthority.Project(pack, facts, rules.View(state));
        result.Allocations.Single().Valid.Should().BeTrue();
        result.Attacks.Single().ToHit.Should().Be(5);
        result.Attacks.Single().Damage.Should().Be("1d8+1 piercing");
        var receipt = facts.Receipts.Single();
        var withoutArrows = new BuildFacts(facts.Choices, facts.Inputs,
            [new EquipmentReceipt(receipt.SelectionId, receipt.OptionId, receipt.Gold,
                receipt.Items.Where(item => item.ElementId != "srd521:item:arrows").ToArray())],
            facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds,
            facts.WeaponAllocations) { AuthoredAdvancement = facts.AuthoredAdvancement };
        var missing = new CharacterComposition(((CharacterComposition)composition).Build, withoutArrows);
        var attack = AuthoredWeaponAuthority.Project(pack, withoutArrows, rules.View(missing)).Attacks.Single();
        attack.ToHit.Should().BeNull();
        attack.Damage.Should().BeNull();
        attack.Issues.Should().Contain(reason => reason.Code == "weapon.ammunition-unavailable");
    }

    [TestMethod]
    public void BowRemainsResolvedWhenEquivalentAmmunitionIsOwnedInMultipleReceipts()
    {
        var (pack, rules, composition) = Fixture("srd521:fighter-package:b", "srd521:fighting-style:archery");
        var facts = BuildRules.Facts(composition);
        var bow = facts.Receipts.Single().Items.Single(item => item.ElementId == "srd521:item:longbow");
        facts = facts with { WeaponAllocations = new(1, [new(bow.Id, "ranged", ["left-hand", "right-hand"])]) };
        var secondReceipt = new EquipmentReceipt(
            "srd521:character:authored-fighter/background/soldier/equipment",
            "srd521:soldier-package:a", 14,
            [new OwnedItem("srd521:character:authored-fighter/background/soldier/equipment/item-1",
                "srd521:item:arrows", 20)]);
        facts = new BuildFacts(facts.Choices, facts.Inputs, [.. facts.Receipts, secondReceipt],
            facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds,
            facts.WeaponAllocations) { AuthoredAdvancement = facts.AuthoredAdvancement };
        var state = new CharacterComposition(((CharacterComposition)composition).Build, facts);

        var attack = AuthoredWeaponAuthority.Project(pack, facts, rules.View(state)).Attacks.Single();

        attack.State.Should().Be("resolved");
        attack.ToHit.Should().Be(5);
        attack.Damage.Should().Be("1d8+1 piercing");
    }

    [TestMethod]
    public void TwoLightWeaponsProduceConditionalStyleAlternative()
    {
        var (pack, rules, composition) = Fixture("srd521:fighter-package:b", "srd521:fighting-style:two-weapon-fighting");
        var facts = BuildRules.Facts(composition);
        var items = facts.Receipts.Single().Items;
        var sword = items.Single(item => item.ElementId == "srd521:item:shortsword");
        var scimitar = items.Single(item => item.ElementId == "srd521:item:scimitar");
        facts = facts with { WeaponAllocations = new(1,
            [new(sword.Id, "melee", ["left-hand"]), new(scimitar.Id, "melee", ["right-hand"])]) };
        var state = new CharacterComposition(((CharacterComposition)composition).Build, facts);
        var result = AuthoredWeaponAuthority.Project(pack, facts, rules.View(state));
        result.Attacks.Should().HaveCount(2).And.OnlyContain(item => item.ToHit == 4);
        result.Attacks.Should().OnlyContain(item => item.Alternatives.Any(effect => effect.Kind == "light-extra-attack"));
    }

    [TestMethod]
    public void GreatWeaponStyleRemainsConditional()
    {
        var (pack, rules, composition) = Fixture("srd521:fighter-package:a", "srd521:fighting-style:great-weapon-fighting");
        var facts = BuildRules.Facts(composition);
        var sword = facts.Receipts.Single().Items.Single(item => item.ElementId == "srd521:item:greatsword");
        facts = facts with { WeaponAllocations = new(1, [new(sword.Id, "melee", ["left-hand", "right-hand"])]) };
        var state = new CharacterComposition(((CharacterComposition)composition).Build, facts);
        var attack = AuthoredWeaponAuthority.Project(pack, facts, rules.View(state)).Attacks.Single();
        attack.ToHit.Should().Be(4);
        attack.Damage.Should().Be("2d6+2 slashing");
        attack.Alternatives.Should().ContainSingle(effect => effect.Kind == "damage-die-minimum");
    }

    private static (ContentPack Pack, BuildRules Rules, ICharacterComposition Composition) Fixture(string package, string style)
    {
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        const string root = "srd521:character:authored-fighter";
        const string fighter = root + "/class/srd521:class:fighter";
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, root);
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version, root,
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key], null, [binding]));
        var rules = new BuildRules(pack, binding, policy);
        var composition = rules.RecordChoice(rules.Initialize(binding), root + "/class", ["srd521:class:fighter"]);
        composition = rules.ChangeAbilityGeneration(composition, "physical-dice", false);
        composition = rules.AssignAbilities(composition, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 13, ["constitution"] = 15,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        });
        composition = rules.RecordChoice(composition, fighter + "/fighting-style", [style]);
        composition = rules.RecordChoice(composition, fighter + "/equipment", [package]);
        composition = rules.ClaimEquipment(composition, fighter + "/equipment");
        return (pack, rules, composition);
    }

    private static string ReadSyntheticCandidate()
    {
        return ReadCandidate()
            .Replace("srd-5.2.1-fighter-authored", "synthetic-weapon-content", StringComparison.Ordinal)
            .Replace("srd521:character:authored-fighter", "synthetic:character:builder", StringComparison.Ordinal)
            .Replace("srd521:class:fighter", "synthetic:class:guardian", StringComparison.Ordinal);
    }

    private static string ReadCandidate()
    {
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
