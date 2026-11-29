using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05WieldIntentPersistenceTests
{
    [TestMethod]
    public void WeaponPinRetainsIntentAcrossCopiesAndStrictReconstitution()
    {
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.2.0", "srd521:character:default");
        var ruleset = new Ruleset();
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.2.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var rules = new BuildRules(pack, binding);
        var initialized = (CharacterComposition)rules.Initialize(binding);
        BuildRules.Facts(initialized).WieldIntents.Should().BeEmpty();
        ruleset.Validate(binding, initialized);
        var facts = BuildRules.Facts(initialized);
        var saved = new CharacterComposition(initialized.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement,
                [new WieldIntent("removed-owned-item", ["left", "right"])]));
        rules.Validate(saved);
        var serialized = JsonSerializer.Serialize(saved);
        var reopened = ruleset.DeserializePersistedComposition(serialized);
        ruleset.Validate(binding, reopened);
        BuildRules.Facts(reopened).WieldIntents.Should().ContainSingle()
            .Which.HandIds.Should().Equal("left", "right");
        var changed = rules.AssignAbilities(reopened, new Dictionary<string, int>());
        BuildRules.Facts(changed).WieldIntents.Should().BeEquivalentTo(BuildRules.Facts(reopened).WieldIntents);
        Action oldPin = () => ruleset.Validate(new("srd-5.2.1-f05", "1.1.0", "srd521:character:default"), reopened);
        oldPin.Should().Throw<InvalidSavedBuildCompositionException>();
        Action malformed = () => ruleset.DeserializePersistedComposition(serialized.Replace(
            "\"WieldIntents\":[{\"OwnedItemId\":\"removed-owned-item\",\"HandIds\":[\"left\",\"right\"]}]",
            "\"WieldIntents\":null", StringComparison.Ordinal));
        malformed.Should().Throw<JsonException>();
    }
}
