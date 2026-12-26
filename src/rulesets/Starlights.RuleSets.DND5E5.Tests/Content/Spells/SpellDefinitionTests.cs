using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Content.Spells;

namespace Starlights.RuleSets.DND5E5.Tests.Content.Spells;

[TestClass]
public sealed class SpellDefinitionTests
{
    private const string _spell = """
        {
          "level": 1,
          "school": "evocation",
          "castingTime": "action",
          "range": "120 feet",
          "duration": "instantaneous",
          "components": {
            "verbal": true,
            "somatic": true,
            "material": "A small glass bead."
          },
          "ritual": true,
          "concentration": true
        }
        """;

    [TestMethod]
    public void Read_RegisteredRulesetParsesNamedSpellProperty()
    {
        // arrange
        var reader = Reader();
        var json = Pack($"{{\"spell\":{_spell}}}");

        // act
        var document = reader.Read(json);

        // assert
        document.Elements.Values.Single().GetComponent<SpellDefinitionComponent>()
            .Should().BeEquivalentTo(new SpellDefinitionComponent(
                1, "evocation", "action", "120 feet", new SpellComponents(true, true, "A small glass bead."))
            {
                Duration = "instantaneous",
                Ritual = true,
                Concentration = true
            });
    }

    [TestMethod]
    public void Read_OmittedSpellDoesNotCreateASpellComponent()
    {
        // arrange
        var reader = Reader();

        // act
        var document = reader.Read(Pack("{}"));

        // assert
        document.Elements.Values.Single().GetComponent<SpellDefinitionComponent>().Should().BeNull();
    }

    [TestMethod]
    public void Read_OmittedOptionalSpellFieldsPreservesAbsenceAndFalseDefaults()
    {
        // arrange
        var reader = Reader();
        var spell = JsonNode.Parse(_spell)!.AsObject();
        spell.Remove("duration");
        spell.Remove("ritual");
        spell.Remove("concentration");
        spell["components"]!.AsObject().Remove("material");

        // act
        var document = reader.Read(Pack(new JsonObject { ["spell"] = spell }.ToJsonString()));

        // assert
        document.Elements.Values.Single().GetComponent<SpellDefinitionComponent>()
            .Should().BeEquivalentTo(new SpellDefinitionComponent(
                1, "evocation", "action", "120 feet", new SpellComponents(true, true, null)));
    }

    [TestMethod]
    [DataRow("level", "-1")]
    [DataRow("level", "1.5")]
    [DataRow("level", "\"1\"")]
    [DataRow("level", "null")]
    [DataRow("school", "\"\"")]
    [DataRow("castingTime", "3")]
    [DataRow("range", "null")]
    [DataRow("components", "[]")]
    [DataRow("components", "{\"verbal\":true}")]
    [DataRow("components", "{\"verbal\":\"yes\",\"somatic\":true}")]
    [DataRow("components", "{\"verbal\":true,\"somatic\":true,\"material\":false}")]
    [DataRow("components", "{\"verbal\":true,\"somatic\":true,\"unknown\":true}")]
    [DataRow("duration", "false")]
    [DataRow("ritual", "\"yes\"")]
    [DataRow("concentration", "null")]
    [DataRow("unknown", "true")]
    public void Read_RejectsMalformedOrUnsupportedSpellFields(string field, string value)
    {
        // arrange
        var reader = Reader();
        var spell = JsonNode.Parse(_spell)!.AsObject();
        spell[field] = JsonNode.Parse(value);
        var json = Pack(new JsonObject { ["spell"] = spell }.ToJsonString());

        // act
        var read = () => reader.Read(json);

        // assert
        read.Should().Throw<InvalidOperationException>().WithMessage("*spell definition*");
    }

    [TestMethod]
    [DataRow("level")]
    [DataRow("school")]
    [DataRow("castingTime")]
    [DataRow("range")]
    [DataRow("components")]
    public void Read_RejectsMissingRequiredSpellFields(string field)
    {
        // arrange
        var reader = Reader();
        var spell = JsonNode.Parse(_spell)!.AsObject();
        spell.Remove(field);
        var json = Pack(new JsonObject { ["spell"] = spell }.ToJsonString());

        // act
        var read = () => reader.Read(json);

        // assert
        read.Should().Throw<InvalidOperationException>().WithMessage("*spell definition*");
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("\"spell\"")]
    public void Read_RejectsANonObjectSpellDeclaration(string spell)
    {
        // arrange
        var reader = Reader();
        var json = Pack($"{{\"spell\":{spell}}}");

        // act
        var read = () => reader.Read(json);

        // assert
        read.Should().Throw<InvalidOperationException>().WithMessage("*spell definition*");
    }

    [TestMethod]
    public void Read_DndRegistrationDoesNotEnableSpellPropertiesForAnotherOwner()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry(
            [new ContentPackInterpreter(), new OtherRegistration()]));
        var json = Pack($"{{\"spell\":{_spell}}}", ruleset: "OTHER");

        // act
        var read = () => reader.Read(json);

        // assert
        read.Should().Throw<InvalidOperationException>().WithMessage("*OTHER*spell*");
    }

    [TestMethod]
    public void Interpret_PreservesTheParsedSpellComponent()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var document = reader.Read(Pack($"{{\"spell\":{_spell}}}"));
        var spell = document.Elements.Values.Single().GetComponent<SpellDefinitionComponent>();

        // act
        var pack = interpreter.Interpret(document);

        // assert
        pack.Elements.Values.Single().Property<SpellDefinitionComponent>().Should().BeSameAs(spell);
    }

    [TestMethod]
    public void Interpret_RejectsSpellPropertiesOnANonSpellElement()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var document = reader.Read(Pack($"{{\"spell\":{_spell}}}", elementType: "feature"));

        // act
        var interpret = () => interpreter.Interpret(document);

        // assert
        interpret.Should().Throw<InvalidOperationException>().WithMessage("*spell Element*");
    }

    [TestMethod]
    public void Interpret_RejectsAMissingTypedSpellComponent()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new UntypedSpellRegistration()]));
        var document = reader.Read(Pack($"{{\"spell\":{_spell}}}"));
        var interpreter = new ContentPackInterpreter();

        // act
        var interpret = () => interpreter.Interpret(document);

        // assert
        interpret.Should().Throw<InvalidOperationException>().WithMessage("*missing or mismatched*");
    }

    private static ContentPackReader Reader()
    {
        return new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
    }

    private static string Pack(string properties, string ruleset = "DND5E5", string elementType = "spell")
    {
        return $$"""
            {
              "format": "starlights-content/1",
              "id": "spell-demo",
              "name": "Spell parsing demo",
              "version": "0.1.0",
              "licence": "MIT",
              "attribution": "Original synthetic Starlights fixture; not game rules evidence.",
              "elements": [{
                "id": "demo:spell:ember-bolt",
                "name": "Ember Bolt",
                "type": "{{elementType}}",
                "ruleset": "{{ruleset}}",
                "properties": {{properties}},
                "rules": []
              }]
            }
            """;
    }

    private sealed class OtherRegistration : IRulesetContentRegistration
    {
        public string RulesetId => "OTHER";
    }

    private sealed class UntypedSpellRegistration : IRulesetContentPropertyRegistration
    {
        public string RulesetId => "DND5E5";

        public IReadOnlyList<IContentElementComponentReader> PropertyReaders { get; } =
            [new UntypedSpellReader()];
    }

    private sealed record UntypedSpellComponent : IContentElementComponent;

    private sealed class UntypedSpellReader : IContentElementComponentReader
    {
        public string FieldName => "spell";

        public IContentElementComponent Read(JsonElement value)
        {
            return new UntypedSpellComponent();
        }
    }
}
