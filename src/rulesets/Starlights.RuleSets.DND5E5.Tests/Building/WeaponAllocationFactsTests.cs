using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class WeaponAllocationFactsTests
{
    [TestMethod]
    [DataRow(CompositionEditKind.Choice)]
    [DataRow(CompositionEditKind.EquipmentAllocation)]
    [DataRow(CompositionEditKind.CapabilityEdit)]
    public void ExistingEditsCannotReplaceAllocationFacts(CompositionEditKind kind)
    {
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version,
            "srd521:character:authored-fighter", "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key], [key.Content], [key.Content]));
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var before = (CharacterComposition)new BuildRules(pack, key.Content, policy).Initialize(key.Content);
        var forged = new CharacterComposition(before.Build, before.Facts! with
        {
            WeaponAllocations = new WeaponAllocationFacts(1, [new("owned", "melee", ["left-hand"])])
        });
        var context = new CompositionEditContext(kind, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 0));
        provider.Invoking(value => value.Reconcile(before, forged, context))
            .Should().Throw<InvalidOperationException>().WithMessage("*weapon allocation transition*");
    }

    [TestMethod]
    public void AuthoredWeaponPinInitializesAndRequiresOnlyItsExplicitAllocationAuthority()
    {
        var binding = new CharacterContentBinding(
            "srd-5.2.1-fighter-authored", "1.8.0", "srd521:character:authored-fighter");
        var key = new CharacterCapabilityKey(
            "DND5E5", binding.PackId, binding.PackVersion, binding.CharacterElementId,
            "character-advancement", 2);
        var ruleset = new Ruleset(new AuthoredCapabilityKeys([key], null, [binding]));
        var initialized = (CharacterComposition)ruleset.Initialize(binding);
        var facts = initialized.Facts!;

        facts.WeaponAllocations.Should().BeEquivalentTo(new WeaponAllocationFacts(1, []));
        ruleset.Validate(binding, initialized);

        BuildFacts Rebuild(string? weaponId = null, WeaponAllocationFacts? allocations = null)
        {
            return new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, weaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, allocations)
            {
                AuthoredAdvancement = facts.AuthoredAdvancement
            };
        }

        var missing = new CharacterComposition(initialized.Build, Rebuild());
        var singular = new CharacterComposition(initialized.Build,
            Rebuild(weaponId: "owned-a", allocations: facts.WeaponAllocations));
        Action[] invalid = [
            () => ruleset.Validate(binding, missing),
            () => ruleset.Validate(binding, singular),
        ];
        foreach (var action in invalid)
        {
            action.Should().Throw<InvalidSavedBuildCompositionException>();
        }

        var otherBinding = new CharacterContentBinding("srd-5.2.1-fighter-authored", "9.9.9-test",
            "srd521:character:authored-fighter");
        var unrelated = new CharacterComposition(new BuildPart("awaiting-choices"),
            BuildFacts.Empty with { WeaponAllocations = new WeaponAllocationFacts(1, []) });
        Action wrongPin = () => ruleset.Validate(otherBinding, unrelated);
        wrongPin.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void AllocationFacts_CanonicalizeAndRoundTripWithoutMutableAliases()
    {
        // arrange
        var hands = new List<string> { "right-hand" };
        var entries = new List<WeaponAllocationFacts.Entry>
        {
            new("owned-b", "ranged", hands),
            new("owned-a", "melee", ["left-hand"])
        };
        var facts = new WeaponAllocationFacts(1, entries);
        hands.Clear();
        entries.Clear();
        var twoHanded = new WeaponAllocationFacts.Entry("owned-c", "melee", ["right-hand", "left-hand"]);
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"),
            BuildFacts.Empty with { WeaponAllocations = facts });
        var policy = new Ruleset();

        // act
        var json = JsonSerializer.Serialize(composition);
        var restored = (CharacterComposition)policy.DeserializePersistedComposition(json);

        // assert
        restored.Facts!.WeaponAllocations!.Entries.Select(item => item.OwnedItemId)
            .Should().Equal("owned-a", "owned-b");
        restored.Facts.WeaponAllocations.Entries[0].HandIds.Should().Equal("left-hand");
        twoHanded.HandIds.Should().Equal("left-hand", "right-hand");
        json.Should().Contain("\"version\":1").And.Contain("\"ownedItemId\":\"owned-a\"");
    }

    [TestMethod]
    public void AllocationFacts_RejectInvalidVersionEntriesItemsAndOverlappingHands()
    {
        // arrange
        var one = new WeaponAllocationFacts.Entry("owned-a", "melee", ["left-hand"]);
        var two = new WeaponAllocationFacts.Entry("owned-b", "melee", ["left-hand"]);

        // act / assert
        Action[] invalid = [
            () => new WeaponAllocationFacts(2, []),
            () => new WeaponAllocationFacts(1,
                [one, new WeaponAllocationFacts.Entry("owned-a", "ranged", ["right-hand"])]),
            () => new WeaponAllocationFacts(1, [one, two]),
            () => new WeaponAllocationFacts.Entry("", "melee", ["left-hand"]),
            () => new WeaponAllocationFacts.Entry("owned", "melee", ["left-hand", "left-hand"]),
            () => new WeaponAllocationFacts(1, [
                one,
                new WeaponAllocationFacts.Entry("owned-b", "melee", ["right-hand"]),
                new WeaponAllocationFacts.Entry("owned-c", "melee", ["third-hand"])
            ])
        ];
        foreach (var action in invalid)
        {
            action.Should().Throw<ArgumentException>();
        }
    }

    [TestMethod]
    public void PersistedAllocationFacts_RejectMissingNullDuplicateUnknownAndWrongCasedMembers()
    {
        // arrange
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"),
            BuildFacts.Empty with { WeaponAllocations = new WeaponAllocationFacts(1, []) });
        var json = JsonSerializer.Serialize(composition);
        var policy = new Ruleset();
        var validAllocation = "{\"version\":1,\"entries\":[]}";
        var invalidAllocations = new[]
        {
            "null",
            "{\"version\":1}",
            "{\"version\":1,\"entries\":[],\"extra\":true}",
            "{\"Version\":1,\"entries\":[]}",
            "{\"version\":2,\"entries\":[]}",
            "{\"version\":1,\"entries\":[null]}",
            "{\"version\":1,\"entries\":[{\"ownedItemId\":\"x\",\"useId\":\"melee\",\"handIds\":[\"left-hand\"],\"extra\":1}]}"
        };

        // act / assert
        foreach (var allocation in invalidAllocations)
        {
            var malformed = json.Replace(validAllocation, allocation, StringComparison.Ordinal);
            policy.Invoking(value => value.DeserializePersistedComposition(malformed))
                .Should().Throw<JsonException>();
        }

        var duplicate = json.Replace($"\"WeaponAllocations\":{validAllocation}",
            $"\"WeaponAllocations\":{validAllocation},\"WeaponAllocations\":{validAllocation}",
            StringComparison.Ordinal);
        policy.Invoking(value => value.DeserializePersistedComposition(duplicate)).Should().Throw<JsonException>();
    }
}
