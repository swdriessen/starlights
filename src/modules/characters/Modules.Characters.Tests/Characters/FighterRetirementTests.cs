using AwesomeAssertions;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterRetirementTests
{
    [TestMethod]
    [DataRow("1.0.0", "srd521:character:default")]
    [DataRow("1.3.0", "srd521:character:default")]
    [DataRow("99.0.0", "other:character")]
    public void RetiredPackIsRejectedForAnyVersionAndCharacterElement(string version, string characterElement)
    {
        // arrange
        var ruleset = new Ruleset();
        var binding = new CharacterContentBinding("srd-5.2.1-f05", version, characterElement);
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"), BuildFacts.Empty);

        // act
        Action initialize = () => ruleset.Initialize(binding);
        Action validate = () => ruleset.Validate(binding, composition);
        Action construct = () => _ = new CharacterBuild(ruleset, binding, composition);

        // assert
        initialize.Should().Throw<InvalidSavedBuildCompositionException>();
        validate.Should().Throw<InvalidSavedBuildCompositionException>();
        construct.Should().Throw<InvalidSavedBuildCompositionException>();
        ruleset.RequiredValidatorFor(binding).Should().BeNull();
    }

    [TestMethod]
    public void DirectAndPersistedReadersRejectRetiredFields()
    {
        var caseInsensitive = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var camelCase = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
        var directPayloads = new[]
        {
            """{"Choices":{},"Inputs":{},"Receipts":[],"ArmorId":null,"WeaponId":null,"Advancement":null}""",
            """{"Choices":{},"Inputs":{},"Receipts":[],"ArmorId":null,"WeaponId":null,"WieldIntents":null}""",
            """{"Choices":{},"Inputs":{},"Receipts":[],"ArmorId":null,"WeaponId":null,"ADVANCEMENT":null,"advancement":null}""",
            """{"choices":{},"inputs":{},"receipts":[],"armorId":null,"weaponId":null,"advancement":null}"""
        };

        Action readDefault = () => JsonSerializer.Deserialize<BuildFacts>(directPayloads[0]);
        Action readWield = () => JsonSerializer.Deserialize<BuildFacts>(directPayloads[1], caseInsensitive);
        Action readDuplicate = () => JsonSerializer.Deserialize<BuildFacts>(directPayloads[2], caseInsensitive);
        Action readCamel = () => JsonSerializer.Deserialize<BuildFacts>(directPayloads[3], camelCase);

        readDefault.Should().Throw<JsonException>();
        readWield.Should().Throw<JsonException>();
        readDuplicate.Should().Throw<JsonException>();
        readCamel.Should().Throw<JsonException>();

        var ruleset = new Ruleset();
        foreach (var legacyMember in new[] { "Advancement", "WieldIntents" })
        {
            var json = "{\"Build\":{\"Stage\":\"awaiting-choices\"},\"Facts\":{\"Choices\":{},\"Inputs\":{},"
                + "\"Receipts\":[],\"ArmorId\":null,\"WeaponId\":null,\"" + legacyMember + "\":null}}";
            Action persistedRead = () => ruleset.DeserializePersistedComposition(json);
            persistedRead.Should().Throw<JsonException>();
        }
    }

    [TestMethod]
    public void RetiredPackContentIsRejectedWithoutItsLegacyInterpreter()
    {
        // arrange
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json")!;
        var interpreter = new ContentPackInterpreter();

        // act
        Action interpret = () => interpreter.Interpret(
            new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));

        // assert
        interpret.Should().Throw<InvalidOperationException>();
    }

}
