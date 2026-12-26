using AwesomeAssertions;
using System.Text.Json.Nodes;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Tests.Content;

[TestClass]
public sealed class AuthoredWeaponContentTests
{
    [TestMethod]
    public void Read_AuthoredWeaponSuccessor_UsesClosedRolesProfilesAndTypedStyleEffects()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));

        // act
        var pack = interpreter.Interpret(reader.Read(ReadCandidate()));
        pack.ValidateWeaponAllocationContent("srd521:character:authored-fighter");

        // assert
        pack.Version.Should().Be("1.8.0");
        pack.Elements["srd521:class:fighter"].Property<WeaponProficiencyProperty>()!.Categories
            .Should().Equal("simple", "martial");
        pack.Elements["srd521:item:studded-leather"].Property<ArmorProperty>()
            .Should().Be(new ArmorProperty(12, true));
        pack.Elements["srd521:item:studded-leather"].Property<ItemRoleProperty>()!.Role.Should().Be("worn-armor");
        pack.Elements["srd521:item:scimitar"].Property<WeaponProfileProperty>()!.Traits
            .Should().Contain("light").And.Contain("finesse");
        pack.Elements["srd521:item:longbow"].Property<WeaponProfileProperty>()!.Uses.Single()
            .AmmunitionItemId.Should().Be("srd521:item:arrows");
        pack.Elements["srd521:fighter-package:b"].Property<PackageProperty>()!.Items
            .Select(item => item.Target).Should().Contain("srd521:item:studded-leather")
            .And.Contain("srd521:item:scimitar").And.Contain("srd521:item:shortsword")
            .And.Contain("srd521:item:longbow");
        pack.Elements["srd521:fighter-package:b"].Description.Should().NotContain("cannot yet");
        pack.Elements["srd521:item:spear"].Property<WeaponProfileProperty>().Should().BeNull();
        pack.Elements.Values.Select(element => element.Property<HandPositionsProperty>())
            .Where(body => body is not null).Should().ContainSingle();
        pack.Elements["srd521:fighting-style:great-weapon-fighting"]
            .Property<FeatDefinitionProperty>()!.Effects.Should()
            .ContainSingle().Which.Should().BeOfType<FeatDefinitionProperty.MeleeTwoHandDamageDieMinimum>();
    }

    [TestMethod]
    [DataRow("unsupported-profile")]
    [DataRow("invalid-role")]
    [DataRow("armor-role-mismatch")]
    [DataRow("unsupported-proficiency")]
    [DataRow("invalid-gwf-effect")]
    [DataRow("extra-gwf-effect-field")]
    [DataRow("missing-body")]
    [DataRow("duplicate-body")]
    [DataRow("missing-item-role")]
    [DataRow("weapon-without-profile")]
    [DataRow("missing-ammunition-role")]
    [DataRow("missing-ammunition-reference")]
    [DataRow("disconnected-body")]
    [DataRow("conditional-body")]
    [DataRow("selection-body")]
    [DataRow("ambiguous-body")]
    public void Read_AuthoredWeaponSuccessor_RejectsOutsideItsClosedSchema(string mutation)
    {
        // arrange
        var content = ReadCandidate();
        content = mutation switch
        {
            "unsupported-profile" => ReplaceFirst(content, "\"finesse\"", "\"versatile\""),
            "invalid-role" => ReplaceFirst(content, "\"role\": \"weapon\"", "\"role\": \"inventory-only\""),
            "armor-role-mismatch" => ReplaceFirst(content, "\"role\": \"worn-armor\"", "\"role\": \"weapon\""),
            "unsupported-proficiency" => ReplaceFirst(content, "\"martial\"", "\"arcane\""),
            "invalid-gwf-effect" => ReplaceFirst(content, "\"rolledAtMost\": 2", "\"rolledAtMost\": 1"),
            "extra-gwf-effect-field" => ReplaceFirst(content, "\"treatedAs\": 3",
                "\"treatedAs\": 3,\n              \"extra\": true"),
            "missing-body" => Mutate(content, root => RemoveProperty(
                Element(root, "srd521:species:human"), "hand-positions")),
            "duplicate-body" => Mutate(content, root =>
            {
                var body = Element(root, "srd521:species:human").DeepClone();
                body["id"] = "synthetic:species:second-body";
                root["elements"]!.AsArray().Add(body);
            }),
            "missing-item-role" => Mutate(content, root =>
                RemoveProperty(Element(root, "srd521:item:greatsword"), "item-role")),
            "weapon-without-profile" => Mutate(content, root =>
                RemoveProperty(Element(root, "srd521:item:greatsword"), "weapon-v2")),
            "missing-ammunition-role" => Mutate(content, root =>
                RemoveProperty(Element(root, "srd521:item:arrows"), "item-role")),
            "missing-ammunition-reference" => Mutate(content, root =>
            {
                var profile = Element(root, "srd521:item:longbow")["properties"]!.AsArray()
                    .Single(property => property!["kind"]!.GetValue<string>() == "weapon-v2")!;
                profile["uses"]![0]!["ammunitionItemId"] = "missing:item:ammo";
            }),
            "disconnected-body" => Mutate(content, root =>
            {
                var grant = BodyGrant(root);
                grant.Parent!.AsArray().Remove(grant);
            }),
            "conditional-body" => Mutate(content, root =>
                BodyGrant(root)["requirement"] = JsonNode.Parse(
                    """{"subject":"current-or-nearest","progression":"class-level","atLeast":2}""")),
            "selection-body" => Mutate(content, root =>
            {
                var grant = BodyGrant(root);
                grant["kind"] = "selection";
                grant.Remove("target");
                grant["options"] = JsonNode.Parse("""{"ids":["srd521:species:human"]}""");
            }),
            "ambiguous-body" => Mutate(content, root =>
            {
                var grant = BodyGrant(root);
                var second = grant.DeepClone();
                second["id"] = "second-body-grant";
                second["requirement"] = JsonNode.Parse(
                    """{"subject":"current-or-nearest","progression":"class-level","atLeast":2}""");
                grant.Parent!.AsArray().Add(second);
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(mutation))
        };
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));

        // act
        var interpret = () => interpreter.Interpret(reader.Read(content))
            .ValidateWeaponAllocationContent("srd521:character:authored-fighter");

        // assert
        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Derive_UnsupportedNumericFeatDoesNotEnableNumericFacts()
    {
        // arrange
        var content = Mutate(ReadCandidate(), root =>
        {
            var properties = Element(root, "srd521:general-feat:ability-score-improvement")["properties"]!.AsArray();
            properties.Single(property => property!["kind"]!.GetValue<string>() == "feat-definition")!
                ["benefitsComplete"] = false;
        });
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(content));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, "srd521:character:authored-fighter");

        // act
        var capabilities = AuthoredContentCapabilities.Derive(pack, binding);

        // assert
        capabilities.NumericFeats.Should().BeFalse();
        capabilities.WeaponAllocations.Should().BeTrue();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Derive_RejectsUnpairedWeaponClaims(bool keepRoles)
    {
        // arrange
        var content = Mutate(ReadCandidate(), root =>
        {
            foreach (var element in root["elements"]!.AsArray())
            {
                if (element!["properties"] is not JsonArray properties)
                {
                    continue;
                }
                for (var index = properties.Count - 1; index >= 0; index--)
                {
                    var property = properties[index]!;
                    var kind = property["kind"]!.GetValue<string>();
                    if (keepRoles && kind == "weapon-v2")
                    {
                        properties.RemoveAt(index);
                    }
                    else if (!keepRoles && kind == "item-role" && property["role"]!.GetValue<string>() == "weapon")
                    {
                        property["role"] = "inventory-only";
                    }
                }
            }
        });
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(content));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, "srd521:character:authored-fighter");

        // act
        var derive = () => AuthoredContentCapabilities.Derive(pack, binding);

        // assert
        derive.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Derive_InventoryRolesAloneDoNotClaimWeapons()
    {
        // arrange
        var content = Mutate(ReadCandidate(), root =>
        {
            foreach (var element in root["elements"]!.AsArray())
            {
                if (element!["properties"] is not JsonArray properties)
                {
                    continue;
                }
                for (var index = properties.Count - 1; index >= 0; index--)
                {
                    var property = properties[index]!;
                    var kind = property["kind"]!.GetValue<string>();
                    if (kind == "weapon-v2")
                    {
                        properties.RemoveAt(index);
                    }
                    else if (kind == "item-role" && property["role"]!.GetValue<string>() == "weapon")
                    {
                        property["role"] = "inventory-only";
                    }
                }
            }
        });
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(content));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, "srd521:character:authored-fighter");

        // act
        var capabilities = AuthoredContentCapabilities.Derive(pack, binding);

        // assert
        capabilities.WeaponAllocations.Should().BeFalse();
        capabilities.NumericFeats.Should().BeTrue();
    }

    private static JsonObject BodyGrant(JsonNode root)
    {
        return Element(root, "srd521:character:authored-fighter")["rules"]!.AsArray()
            .Select(rule => rule!.AsObject())
            .Single(rule => rule["target"]?.GetValue<string>() == "srd521:species:human");
    }

    private static string ReadCandidate()
    {
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json");
        stream.Should().NotBeNull();
        using var text = new StreamReader(stream!);
        return text.ReadToEnd();
    }

    private static string ReplaceFirst(string value, string oldValue, string newValue)
    {
        var index = value.IndexOf(oldValue, StringComparison.Ordinal);
        index.Should().BeGreaterThanOrEqualTo(0);
        return value.Remove(index, oldValue.Length).Insert(index, newValue);
    }

    private static string Mutate(string value, Action<JsonNode> mutation)
    {
        var root = JsonNode.Parse(value)!;
        mutation(root);
        return root.ToJsonString();
    }

    private static JsonObject Element(JsonNode root, string id)
    {
        return root["elements"]!.AsArray().Select(element => element!.AsObject())
            .Single(element => element["id"]!.GetValue<string>() == id);
    }

    private static void RemoveProperty(JsonObject element, string kind)
    {
        var properties = element["properties"]!.AsArray();
        var index = properties.Select((property, index) => (property, index))
            .Single(item => item.property!["kind"]!.GetValue<string>() == kind).index;
        properties.RemoveAt(index);
    }
}
