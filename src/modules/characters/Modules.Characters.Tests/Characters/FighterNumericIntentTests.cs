using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterNumericIntentTests
{
    private const string _entryId = "11111111-1111-4111-8111-111111111111";

    [TestMethod]
    public void VersionTwoCopiesAndRoundTripsTypedIntentWithoutAcceptingTheHistoricalPin()
    {
        var path = new List<string> { "srd521:class:fighter", "class-level:4" };
        var increases = new List<FighterAdvancementFacts.AbilityIncrease>
        {
            new("srd521:ability:strength", 1),
            new("srd521:ability:constitution", 1)
        };
        var decision = new FighterAdvancementFacts.AbilityIncreaseDecision(
            _entryId, path, "advancement", "new:asi", "ability-increase", increases);
        var facts = MakeFacts(2, [decision]);
        facts.ValidateStructure();
        path.Clear();
        increases.Clear();
        facts.AbilityIncreases![0].GrantPath.Should().HaveCount(2);
        facts.AbilityIncreases[0].Increases.Should().HaveCount(2);

        var composition = Composition(facts);
        var json = JsonSerializer.Serialize(composition);
        var decoded = (CharacterComposition)new Ruleset().DeserializePersistedComposition(json);
        var roundTrip = decoded.Facts!.Advancement!;
        roundTrip.ValidateStructure();
        roundTrip.Version.Should().Be(4);
        roundTrip.AbilityIncreases![0].Increases.Select(increase => increase.Amount).Should().Equal(1, 1);
        new Ruleset().Validate(
            new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default"), decoded);
        Action validate = () => new Ruleset().Validate(
            new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default"), decoded);
        validate.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void VersionOneWireShapeStaysUnchangedAndRejectsAnAddedNullMember()
    {
        var v1 = MakeFacts(1, null);
        v1.ValidateStructure();
        var json = JsonSerializer.Serialize(Composition(v1));
        json.Should().NotContain("AbilityIncreases");
        var decoded = (CharacterComposition)new Ruleset().DeserializePersistedComposition(json);
        decoded.Facts!.Advancement!.Version.Should().Be(4);
        decoded.Facts.Advancement.AbilityIncreases.Should().BeEmpty();
        var injected = json.Replace("\"Version\":1", "\"Version\":1,\"AbilityIncreases\":null", StringComparison.Ordinal);
        Action decode = () => new Ruleset().DeserializePersistedComposition(injected);
        decode.Should().Throw<JsonException>();
    }

    [TestMethod]
    public void VersionTwoRejectsMalformedAndDuplicateNumericIntent()
    {
        var valid = Decision([new("srd521:ability:strength", 2)]);
        MakeFacts(2, [valid]).ValidateStructure();
        var bad = new[]
        {
            Decision([]),
            Decision([new("srd521:ability:strength", 0)]),
            Decision([new("srd521:ability:strength", 2), new("srd521:ability:constitution", 1)]),
            Decision([new("srd521:ability:strength", 1), new("srd521:ability:strength", 1)]),
            valid with { EntryId = Guid.NewGuid().ToString("D") },
            valid with { GrantPath = [] }
        };
        foreach (var item in bad)
        {
            Action validate = () => MakeFacts(2, [item]).ValidateStructure();
            validate.Should().Throw<InvalidSavedBuildCompositionException>();
        }

        Action duplicate = () => MakeFacts(2, [valid, valid]).ValidateStructure();
        duplicate.Should().Throw<InvalidSavedBuildCompositionException>();
        Action absent = () => MakeFacts(2, null).ValidateStructure();
        absent.Should().Throw<InvalidSavedBuildCompositionException>();
        Action wrongVersion = () => MakeFacts(1, [valid]).ValidateStructure();
        wrongVersion.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void GenericReconciliationDetectsChangedNumericIntent()
    {
        var original = MakeFacts(2, [Decision([new("srd521:ability:strength", 2)])]);
        var identical = MakeFacts(2, [Decision([new("srd521:ability:strength", 2)])]);
        var changed = MakeFacts(2, [Decision([new("srd521:ability:constitution", 2)])]);
        var removed = MakeFacts(2, []);
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, identical).Should().BeTrue();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, changed).Should().BeFalse();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(original, removed).Should().BeFalse();
        CharacterAdvancementCapabilityProvider.SameAdvancementIntent(MakeFacts(1, null), MakeFacts(2, []))
            .Should().BeFalse();
    }

    private static FighterAdvancementFacts.AbilityIncreaseDecision Decision(
        IReadOnlyList<FighterAdvancementFacts.AbilityIncrease> increases)
    {
        return new(_entryId, ["srd521:class:fighter", "class-level:4"], "advancement",
                "new:asi", "ability-increase", increases);
    }

    private static FighterAdvancementFacts MakeFacts(
        int version, IReadOnlyList<FighterAdvancementFacts.AbilityIncreaseDecision>? increases)
    {
        return new(version,
                [new(_entryId, "srd521:class:fighter", "srd521:character:default/class", 0, 1, true)],
                [],
                [new("22222222-2222-4222-8222-222222222222", _entryId, 1,
                FighterAdvancementFacts.HitPointGainRole.PrimaryStarting,
                FighterAdvancementFacts.HitPointGainMethod.Starting, 10,
                FighterAdvancementFacts.HitPointGainState.Pending, null, null)],
                increases);
    }

    private static CharacterComposition Composition(FighterAdvancementFacts advancement)
    {
        return new(new("awaiting-choices"), new BuildFacts(
                new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, int>(),
                [], null, null, advancement: advancement));
    }
}
