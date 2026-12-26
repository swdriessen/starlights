using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class AuthoredAdvancementFactsTests
{
    private static readonly CharacterCapabilityKey _key =
        new("DND5E5", "test-pack", "1.0.0", "test:character:default", "character-advancement", 2);

    [TestMethod]
    public void ConfiguredRuleset_RequiresAuthoredFactsOnlyOnExactBinding()
    {
        var ruleset = new Ruleset(new AuthoredCapabilityKeys([_key]));
        var composition = ruleset.Initialize(_key.Content);
        ruleset.RequiredValidatorFor(_key.Content).Should().Be(_key);
        ruleset.RequiredValidatorKeys.Should().Contain(_key);
        ruleset.Invoking(policy => policy.Validate(_key.Content, composition)).Should().NotThrow();
        new Ruleset().Invoking(policy => policy.Validate(_key.Content, composition))
            .Should().Throw<InvalidSavedBuildCompositionException>();
        ruleset.Invoking(policy => policy.Validate(
                new CharacterContentBinding("test-pack", "1.0.1", "test:character:default"), composition))
            .Should().Throw<InvalidSavedBuildCompositionException>();
        ruleset.Invoking(policy => policy.Validate(_key.Content,
                new CharacterComposition(new BuildPart("awaiting-choices"), BuildFacts.Empty)))
            .Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void PersistedStartingGain_RoundTripsExplicitNullAndRejectsMissingInput()
    {
        var entryId = Guid.NewGuid();
        var gainId = Guid.NewGuid();
        var facts = new AuthoredAdvancementFacts(1,
            [new(entryId, "test:class:umbra", "test:character:default/class", 1, true)],
            [new(gainId, entryId, "vitality", "test:feature:vitality", 1,
                "automatic-starting", null, null, "pending", null, null)]);
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"),
            BuildFacts.Empty with { AuthoredAdvancement = facts });
        var json = JsonSerializer.Serialize(composition);
        json.Should().Contain("\"RawInput\":null");
        var policy = new Ruleset(new AuthoredCapabilityKeys([_key]));
        var restored = (CharacterComposition)policy.DeserializePersistedComposition(json);
        policy.Validate(_key.Content, restored);
        restored.Facts!.AuthoredAdvancement!.Gains.Single().GainId.Should().Be(gainId);
        var missingRaw = json.Replace("\"RawInput\":null,", "", StringComparison.Ordinal);
        policy.Invoking(value => value.DeserializePersistedComposition(missingRaw)).Should().Throw<JsonException>();
    }

    [TestMethod]
    public void PersistedStartingGain_RejectsContradictoryOrMissingStartingRecord()
    {
        var entryId = Guid.NewGuid();
        var entry = new AuthoredClassEntry(entryId, "test:class:umbra", "selection", 1, true);
        var gain = new AuthoredHitPointGain(Guid.NewGuid(), entryId, "vitality", "element", 1,
            "automatic-starting", null, null, "pending", null, null);
        var missing = new AuthoredAdvancementFacts(1, [entry], []);
        var contradictory = new AuthoredAdvancementFacts(1, [entry], [gain with { RawInput = 8 }]);
        missing.Invoking(value => value.ValidateStructure()).Should().Throw<InvalidSavedBuildCompositionException>();
        contradictory.Invoking(value => value.ValidateStructure()).Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void PersistedEntries_RequireOneGainForEveryRetainedOrAttainedLevel()
    {
        var entryId = Guid.NewGuid();
        var entry = new AuthoredClassEntry(entryId, "test:class:umbra", "selection", 2, true);
        var first = new AuthoredHitPointGain(Guid.NewGuid(), entryId, "vitality", "element", 1,
            "automatic-starting", null, null, "pending", null, null);
        var second = new AuthoredHitPointGain(Guid.NewGuid(), entryId, "vitality", "element", 2,
            "fixed", 5, null, "pending", null, null);
        var fourth = second with { GainId = Guid.NewGuid(), AttainedLevel = 4 };
        new AuthoredAdvancementFacts(1, [entry], [first]).Invoking(value => value.ValidateStructure())
            .Should().Throw<InvalidSavedBuildCompositionException>();
        new AuthoredAdvancementFacts(1, [entry], [first, second, fourth])
            .Invoking(value => value.ValidateStructure()).Should().Throw<InvalidSavedBuildCompositionException>();
        new AuthoredAdvancementFacts(1, [entry with { Level = 1 }], [first, second])
            .Invoking(value => value.ValidateStructure()).Should().NotThrow();
    }
}
