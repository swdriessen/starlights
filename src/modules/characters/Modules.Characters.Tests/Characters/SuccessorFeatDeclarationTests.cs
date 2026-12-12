using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class SuccessorFeatDeclarationTests
{
    private const string _grappler = """
        {
          "kind":"feat-definition",
          "category":"general",
          "repeatability":{"kind":"once"},
          "prerequisite":{"kind":"all","terms":[
            {"kind":"character-level","minimum":4},
            {"kind":"any","terms":[
              {"kind":"ability-score","elementId":"srd521:ability:strength","minimum":13},
              {"kind":"ability-score","elementId":"srd521:ability:dexterity","minimum":13}
            ]}
          ]},
          "abilityIncrease":{"id":"ability-increase","maximum":20,
            "abilityIds":["srd521:ability:strength","srd521:ability:dexterity"],
            "options":[{"count":1,"amount":1}]},
          "effects":[]
        }
        """;

    [TestMethod]
    public void ParsesCompositePrerequisitesRepeatabilityAndNumericDecisions()
    {
        var feat = Parse(_grappler);
        feat.Category.Should().Be("general");
        feat.Repeat.Kind.Should().Be("once");
        feat.Prerequisite.Kind.Should().Be("all");
        feat.Prerequisite.Terms[0].Minimum.Should().Be(4);
        feat.Prerequisite.Terms[1].Kind.Should().Be("any");
        feat.Prerequisite.Terms[1].Terms.Select(term => term.ElementId)
            .Should().Equal("srd521:ability:strength", "srd521:ability:dexterity");
        feat.AbilityIncrease!.Maximum.Should().Be(20);
        feat.AbilityIncrease.Options.Should().ContainSingle(option => option.Count == 1 && option.Amount == 1);

        var asi = _grappler.Replace("\"kind\":\"once\"", "\"kind\":\"repeatable\"", StringComparison.Ordinal)
            .Replace("\"count\":1,\"amount\":1", "\"count\":1,\"amount\":2},{\"count\":2,\"amount\":1", StringComparison.Ordinal);
        var parsedAsi = Parse(asi);
        parsedAsi.Repeat.Kind.Should().Be("repeatable");
        parsedAsi.AbilityIncrease!.Options.Should().HaveCount(2);
        var magic = _grappler.Replace("\"kind\":\"once\"", "\"kind\":\"different-choice\",\"decisionId\":\"spell-list\"", StringComparison.Ordinal);
        Parse(magic).Repeat.DecisionId.Should().Be("spell-list");
    }

    [TestMethod]
    public void ParsesOnlyExplicitlyRangedBonusSenseAndTrainingShapes()
    {
        const string definition = """
            {
              "kind":"feat-definition","category":"fighting-style",
              "repeatability":{"kind":"once"},"prerequisite":{"kind":"none"},
              "effects":[
                {"kind":"ranged-weapon-attack-bonus","id":"ranged-bonus","value":2},
                {"kind":"sense","id":"vision","sense":"truesight","rangeFeet":60},
                {"kind":"proficiency-choice","id":"training","count":3,"types":["skill","tool"]},
                {"kind":"light-weapon-extra-damage-ability-modifier","id":"extra-damage"}
              ]
            }
            """;
        var feat = Parse(definition);
        feat.Effects[0].Should().BeOfType<FeatDefinitionProperty.RangedWeaponAttackBonus>().Which.Value.Should().Be(2);
        feat.Effects[1].Should().BeOfType<FeatDefinitionProperty.Sense>().Which.RangeFeet.Should().Be(60);
        feat.Effects[2].Should().BeOfType<FeatDefinitionProperty.ProficiencyChoice>().Which.Types.Should().Equal("skill", "tool");
        feat.Effects[3].Should().BeOfType<FeatDefinitionProperty.LightWeaponExtraDamageAbilityModifier>();
        Action unscoped = () => Parse(definition.Replace("ranged-weapon-attack-bonus", "weapon-attack-bonus", StringComparison.Ordinal));
        unscoped.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void RejectsUnknownDuplicateNullMalformedAndOutOfRangeDeclarations()
    {
        string[] invalid =
        [
            _grappler.Replace("\"category\":\"general\"", "\"category\":\"general\",\"unknown\":true", StringComparison.Ordinal),
            _grappler.Replace("\"category\":\"general\"", "\"category\":\"general\",\"category\":\"general\"", StringComparison.Ordinal),
            _grappler.Replace("\"abilityIncrease\":{", "\"abilityIncrease\":null,\"unused\":{", StringComparison.Ordinal),
            """{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},"prerequisite":{"kind":"none"},"abilityIncrease":null,"effects":[]}""",
            _grappler.Replace("\"kind\":\"once\"", "\"kind\":\"once\",\"decisionId\":\"unwanted\"", StringComparison.Ordinal),
            _grappler.Replace("\"kind\":\"any\",\"terms\":[", "\"kind\":\"any\",\"minimum\":13,\"terms\":[", StringComparison.Ordinal),
            _grappler.Replace("\"srd521:ability:dexterity\"],", "\"srd521:ability:strength\"],", StringComparison.Ordinal),
            _grappler.Replace("\"maximum\":20", "\"maximum\":30", StringComparison.Ordinal)
                .Replace("\"amount\":1", "\"amount\":2", StringComparison.Ordinal),
            _grappler.Replace("\"count\":1,\"amount\":1", "\"count\":2,\"amount\":2", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            Action parse = () => Parse(json);
            parse.Should().Throw<InvalidOperationException>();
        }
    }

    [TestMethod]
    public void SyntheticFeatChecksCategoryAndReferencesAcrossInterpretedVersions()
    {
        var successor = Fixture("1.1.0", _grappler, "general-feat");
        var pack = Interpret(successor);
        var element = pack.Elements["synthetic:feat:grappler"];
        element.Property<FeatDefinitionProperty>().Should().NotBeNull();
        element.Entries.Single().Description.Should().Contain("Attack action on your turn");

        Action wrongCategory = () => Interpret(Fixture("1.1.0", _grappler, "origin-feat"));
        wrongCategory.Should().Throw<InvalidOperationException>();
        Action missingAbility = () => Interpret(Fixture("1.1.0",
            _grappler.Replace("srd521:ability:strength", "synthetic:missing:ability", StringComparison.Ordinal), "general-feat"));
        missingAbility.Should().Throw<InvalidOperationException>();
        var featurePrerequisite = JsonNode.Parse(_grappler)!.AsObject();
        featurePrerequisite["prerequisite"] = new JsonObject
        {
            ["kind"] = "feature",
            ["elementId"] = "synthetic:missing:feature"
        };
        Action missingFeature = () => Interpret(Fixture("1.1.0", featurePrerequisite.ToJsonString(), "general-feat"));
        missingFeature.Should().Throw<InvalidOperationException>();
        Interpret(Fixture("1.0.0", _grappler, "general-feat"))
            .Elements["synthetic:feat:grappler"].Property<FeatDefinitionProperty>().Should().NotBeNull();
    }

    private static FeatDefinitionProperty Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return FeatDefinitionProperty.Parse(document.RootElement);
    }

    private static string Fixture(string version, string property, string elementType)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        using var reader = new StreamReader(stream);
        var root = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        root["version"] = version;
        var element = new JsonObject
        {
            ["id"] = "synthetic:feat:grappler",
            ["name"] = "Synthetic Grappler",
            ["type"] = elementType,
            ["ruleset"] = "DND5E5",
            ["source"] = "source:srd-5.2.1",
            ["properties"] = new JsonArray(JsonNode.Parse(property)),
            ["sheet"] = new JsonObject
            {
                ["entries"] = new JsonArray(new JsonObject
                {
                    ["id"] = "punch-and-grab",
                    ["description"] = "Once per turn, an Unarmed Strike hit as part of the Attack action on your turn can use Damage and Grapple."
                })
            },
            ["rules"] = new JsonArray()
        };
        root["elements"]!.AsArray().Add(element);
        return root.ToJsonString();
    }

    private static ContentPack Interpret(string json)
    {
        var reader = new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
        return new ContentPackInterpreter().Interpret(reader.Read(json));
    }
}
