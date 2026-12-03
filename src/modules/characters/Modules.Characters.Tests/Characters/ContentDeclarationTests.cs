using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ContentDeclarationTests
{
    private const string _syntheticPack = """
        {
          "format": "starlights-content/1",
          "id": "fixture-f04",
          "name": "F04 Synthetic Fixture",
          "version": "1.0.0",
          "licence": "test-only",
          "attribution": "Original synthetic non-gameplay fixture; not SRD content.",
          "sources": [
            { "id": "source:one", "name": "Fixture Source One" },
            { "id": "source:two", "name": "Fixture Source Two" }
          ],
          "elements": [
            {
              "id": "fixture:character:root",
              "name": "Fixture Character",
              "type": "character",
              "ruleset": "DND5E5",
              "source": "source:one",
              "characterOptions": [
                {
                  "id": "general",
                  "name": "General",
                  "offers": [
                    { "id": "extra", "target": "fixture:rule:extra", "defaultEnabled": true },
                    { "id": "default-on", "target": "fixture:rule:default-on" },
                    { "id": "default-off", "target": "fixture:rule:default-off" }
                  ]
                }
              ],
              "rules": [
                {
                  "id": "grant",
                  "kind": "grant",
                  "target": "fixture:feature:grant",
                  "requirement": { "subject": "character", "abilityInput": "a", "atLeast": 10 }
                },
                {
                  "id": "browse",
                  "kind": "selection",
                  "options": { "ids": [ "fixture:candidate:eligible" ] },
                  "requirement": { "subject": "character", "statistic": "probe.points", "atLeast": 1 }
                }
              ]
            },
            {
              "id": "fixture:ability:a",
              "name": "fixture:ability:a",
              "type": "ability",
              "ruleset": "DND5E5",
              "source": "source:one",
              "ability": { "prefix": "a", "modifier": "floor((a.score - 10) / 2)" },
              "rules": []
            },
            {
              "id": "fixture:feature:grant",
              "name": "fixture:feature:grant",
              "type": "feature",
              "ruleset": "DND5E5",
              "source": "source:two",
              "rules": [
                {
                  "id": "required",
                  "kind": "statistic",
                  "target": { "subject": "character", "statistic": "probe.points" },
                  "operation": "increase",
                  "value": 1,
                  "requirement": { "subject": "character", "fact": "wearing-armor", "is": true }
                }
              ]
            },
            {
              "id": "fixture:candidate:eligible",
              "name": "Silverleaf",
              "type": "candidate",
              "ruleset": "DND5E5",
              "source": "source:two",
              "description": "A silver leaf for the fixture.",
              "requirement": { "subject": "character", "abilityInput": "a", "atLeast": 10 },
              "rules": [
                {
                  "id": "effect",
                  "kind": "statistic",
                  "target": { "subject": "character", "statistic": "probe.points" },
                  "operation": "increase",
                  "value": 2
                }
              ]
            },
            {
              "id": "fixture:candidate:statistic",
              "name": "fixture:candidate:statistic",
              "type": "candidate",
              "ruleset": "DND5E5",
              "source": "source:one",
              "requirement": { "subject": "character", "statistic": "probe.points", "atLeast": 1 },
              "rules": [
                {
                  "id": "stat",
                  "kind": "statistic",
                  "target": { "subject": "character", "statistic": "probe.other" },
                  "operation": "increase",
                  "value": 1
                }
              ]
            },
            {
              "id": "fixture:rule:extra",
              "name": "fixture:rule:extra",
              "type": "rule",
              "ruleset": "DND5E5",
              "source": "source:one",
              "optionDefault": false,
              "rules": []
            },
            {
              "id": "fixture:rule:default-on",
              "name": "fixture:rule:default-on",
              "type": "rule",
              "ruleset": "DND5E5",
              "source": "source:one",
              "optionDefault": true,
              "rules": []
            },
            {
              "id": "fixture:rule:default-off",
              "name": "fixture:rule:default-off",
              "type": "rule",
              "ruleset": "DND5E5",
              "source": "source:one",
              "rules": []
            }
          ]
        }
        """;

    [TestMethod]
    public void DndInterpreter_CompilesStrictSourcesRequirementsAndOfferedOptions()
    {
        var (document, content) = Interpret(_syntheticPack);

        document.Sources.Select(source => source.Id)
            .Should().Equal("source:one", "source:two");
        content.Sources.Keys.Should().BeEquivalentTo("source:one", "source:two");
        content.Elements["fixture:candidate:eligible"].SourceId.Should().Be("source:two");

        var character = content.Elements["fixture:character:root"];
        character.CharacterOptions.Should().ContainSingle();
        character.CharacterOptions[0].Id.Should().Be("general");
        character.CharacterOptions[0].Offers.Select(offer => offer.Id)
            .Should().Equal("extra", "default-on", "default-off");
        character.CharacterOptions[0].Offers[0].TargetElementId.Should().Be("fixture:rule:extra");
        character.CharacterOptions[0].Offers[0].DefaultEnabled.Should().BeTrue();
        character.CharacterOptions[0].Offers[1].DefaultEnabled.Should().BeNull();

        character.Rules[0].Requirement.Should().BeOfType<AbilityInputRequirement>()
            .Which.Should().Be(new AbilityInputRequirement("a", 10));
        character.Rules[1].Requirement.Should().BeOfType<StatisticValueRequirement>()
            .Which.Should().Be(new StatisticValueRequirement("probe.points", 1));
        content.Elements["fixture:candidate:eligible"].Requirement.Should()
            .Be(new AbilityInputRequirement("a", 10));
        content.Elements["fixture:candidate:statistic"].Requirement.Should()
            .Be(new StatisticValueRequirement("probe.points", 1));
        content.Elements["fixture:rule:extra"].OptionDefault.Should().BeFalse();
        content.Elements["fixture:rule:default-on"].OptionDefault.Should().BeTrue();
        content.Elements["fixture:rule:default-off"].OptionDefault.Should().BeNull();
        content.Elements["fixture:feature:grant"].Rules.Single().RequiresArmor.Should().BeTrue();
    }

    [TestMethod]
    public void DndInterpreter_AllowsCandidateRequirementsOnOtherElementTypes()
    {
        var json = _syntheticPack.Replace("\"type\": \"candidate\"", "\"type\": \"origin\"", StringComparison.Ordinal);

        var (_, content) = Interpret(json);

        content.Elements["fixture:candidate:eligible"].Requirement.Should()
            .Be(new AbilityInputRequirement("a", 10));
        content.Elements["fixture:candidate:eligible"].Type.Should().Be("origin");
    }

    [TestMethod]
    public void ContentReader_RejectsMalformedOrUnresolvedSourceDeclarations()
    {
        var invalidPacks = new[]
        {
            _syntheticPack.Replace("\"name\": \"Fixture Source One\"", "\"name\": \"Fixture Source One\", \"extra\": true", StringComparison.Ordinal),
            _syntheticPack.Replace("\"id\": \"source:two\"", "\"id\": \"source:one\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"source\": \"source:one\"", "\"source\": \"source:missing\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"source\": \"source:one\",", "", StringComparison.Ordinal),
            _syntheticPack.Replace("\"sources\": [", "\"sources\": null, \"unusedSources\": [", StringComparison.Ordinal)
        };
        var reader = Reader();

        foreach (var json in invalidPacks)
        {
            var read = () => reader.Read(json);
            read.Should().Throw<InvalidOperationException>();
        }

        var sourceWithoutPackDeclaration = _syntheticPack
            .Replace("\"sources\": [", "\"unusedSources\": [", StringComparison.Ordinal);
        var noSourcePack = () => reader.Read(sourceWithoutPackDeclaration);
        noSourcePack.Should().Throw<InvalidOperationException>()
            .WithMessage("*Source metadata requires a pack Sources declaration*");
    }

    [TestMethod]
    public void DndInterpreter_RejectsUnsupportedRequirementsAndInvalidOptionDeclarations()
    {
        var invalidDeclarations = new[]
        {
            _syntheticPack.Replace("\"abilityInput\": \"a\"", "\"abilityInput\": \"missing\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"statistic\": \"probe.points\", \"atLeast\": 1",
                "\"statistic\": \"probe.unknown\", \"atLeast\": 1", StringComparison.Ordinal),
            _syntheticPack.Replace("\"requirement\": { \"subject\": \"character\", \"abilityInput\": \"a\", \"atLeast\": 10 }",
                "\"requirement\": { \"all\": [] }", StringComparison.Ordinal),
            _syntheticPack.Replace("\"defaultEnabled\": true", "\"defaultEnabled\": \"true\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"target\": \"fixture:rule:extra\"", "\"target\": \"fixture:missing\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"id\": \"extra\"", "\"id\": \"bad/offer\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"offers\": [", "\"offers\": [{ \"id\": \"extra\", \"target\": \"fixture:rule:extra\" },", StringComparison.Ordinal)
        };

        foreach (var json in invalidDeclarations)
        {
            var interpret = () => Interpret(json);
            interpret.Should().Throw<InvalidOperationException>()
                .WithMessage("*D&D mechanics content contains an unsupported or invalid declaration*");
        }
    }

    [TestMethod]
    public void DndInterpreter_RejectsInvalidOptionPathSegmentsAndAdditionalDeclarations()
    {
        var optionWithSelection = _syntheticPack.Replace("\r\n", "\n", StringComparison.Ordinal).Replace(
            "\"optionDefault\": false,\n      \"rules\": []",
            "\"optionDefault\": false,\n      \"rules\": [{ \"id\": \"detail\", \"kind\": \"selection\", \"options\": { \"ids\": [ \"fixture:candidate:eligible\" ] } }]",
            StringComparison.Ordinal);
        var valid = () => Interpret(optionWithSelection);
        valid.Should().NotThrow();
        var invalidDeclarations = new[]
        {
            _syntheticPack.Replace("\"id\": \"fixture:character:root\"", "\"id\": \"fixture:character/root\"", StringComparison.Ordinal),
            optionWithSelection.Replace("\"id\": \"detail\"", "\"id\": \"bad/detail\"", StringComparison.Ordinal),
            optionWithSelection.Replace("fixture:candidate:eligible", "fixture:candidate/eligible", StringComparison.Ordinal),
            _syntheticPack.Replace("\"name\": \"General\"", "\"name\": \"General\", \"extra\": true", StringComparison.Ordinal),
            _syntheticPack.Replace("\"target\": \"fixture:rule:extra\"", "\"target\": \"fixture:candidate:eligible\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"defaultEnabled\": true", "\"defaultEnabled\": true, \"requirement\": {}", StringComparison.Ordinal),
            _syntheticPack.Replace("\"optionDefault\": false", "\"optionDefault\": null", StringComparison.Ordinal),
            _syntheticPack.Replace("\"characterOptions\": [", "\"characterOptions\": [{ \"id\": \"general\", \"name\": \"Duplicate\", \"offers\": [] },", StringComparison.Ordinal),
            _syntheticPack.Replace("\"id\": \"default-on\", \"target\": \"fixture:rule:default-on\"",
                "\"id\": \"default-on\", \"target\": \"fixture:rule:extra\"", StringComparison.Ordinal),
            _syntheticPack.Replace("\"subject\": \"character\", \"abilityInput\": \"a\"", "\"subject\": \"other\", \"abilityInput\": \"a\"", StringComparison.Ordinal)
        };

        foreach (var json in invalidDeclarations)
        {
            var interpret = () => Interpret(json);
            interpret.Should().Throw<InvalidOperationException>();
        }
    }

    [TestMethod]
    public void DndInterpreter_AdaptsOnlyTheExactUnmodifiedReferenceResource()
    {
        var bytes = ReadEmbeddedBytes();
        var json = System.Text.Encoding.UTF8.GetString(bytes);
        var document = Reader().Read(json);
        var originalRawPack = document.RawPack.GetRawText();

        document.RawPackSha256.Should().Be(Convert.ToHexString(SHA256.HashData(bytes)));
        document.RawPackSha256.Should()
            .Be("D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C");
        document.Sources.Should().BeEmpty();

        var content = new ContentPackInterpreter().Interpret(document);

        content.Sources.Values.Should().ContainSingle()
            .Which.Should().Be(new SourceDocument("source:srd-5.2.1", "SRD 5.2.1"));
        content.Elements.Values.Should().NotBeEmpty()
            .And.OnlyContain(element => element.SourceId == "source:srd-5.2.1");
        document.RawPack.GetRawText().Should().Be(originalRawPack);
        originalRawPack.Should().NotContain("\"source\"");
    }

    [TestMethod]
    public void DndInterpreter_RejectsChangedBytesForThePublishedReferenceIdentity()
    {
        var json = System.Text.Encoding.UTF8.GetString(ReadEmbeddedBytes())
            .Replace("\"name\": \"SRD 5.2.1 — Level 1 Reference\"",
                "\"name\": \"Changed reference bytes\"", StringComparison.Ordinal);
        var document = Reader().Read(json);

        var interpret = () => new ContentPackInterpreter().Interpret(document);

        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*published reference content identity has conflicting bytes*");
    }

    [TestMethod]
    public void DndInterpreter_DoesNotInferSourcesForOtherSourceLessVersions()
    {
        var json = System.Text.Encoding.UTF8.GetString(ReadEmbeddedBytes())
            .Replace("\"version\": \"0.2.0\"", "\"version\": \"0.2.1\"", StringComparison.Ordinal);
        var (_, content) = Interpret(json);

        content.Sources.Should().BeEmpty();
        content.Elements.Values.Should().OnlyContain(element => element.SourceId == null);
        var build = () => new BuildRules(content, new("srd-5.2.1", "0.2.1", "srd521:character:default"));
        build.Should().Throw<InvalidOperationException>()
            .WithMessage("*does not support Source-aware Character building*");
    }

    [TestMethod]
    public void BuildRules_RejectsSourceLessAuthoredPackButAcceptsDeclaredSources()
    {
        var pack = JsonNode.Parse(_syntheticPack)!.AsObject();
        pack.Remove("sources");
        foreach (var element in pack["elements"]!.AsArray())
        {
            element!.AsObject().Remove("source");
        }

        var (_, sourceLess) = Interpret(pack.ToJsonString());
        var binding = new CharacterContentBinding("fixture-f04", "1.0.0", "fixture:character:root");
        var unsupported = () => new BuildRules(sourceLess, binding);
        unsupported.Should().Throw<InvalidOperationException>()
            .WithMessage("*does not support Source-aware Character building*");

        var (_, sourced) = Interpret(_syntheticPack);
        var supported = () => new BuildRules(sourced, binding);
        supported.Should().NotThrow();
        sourced.Sources.Should().NotBeEmpty();
        sourced.Elements.Values.Should().OnlyContain(element =>
            element.SourceId != null && sourced.Sources.ContainsKey(element.SourceId));
    }

    [TestMethod]
    public void LegacyInitializationPack_RemainsReadableButCannotCreateAnF04Build()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1.json")!;
        var document = Reader().Read(stream);
        var content = new ContentPackInterpreter().Interpret(document);
        document.Version.Should().Be("0.1.0");
        document.Sources.Should().BeEmpty();
        var unsupported = () => new BuildRules(content, new("srd-5.2.1", "0.1.0", "srd521:character:default"));
        unsupported.Should().Throw<InvalidOperationException>()
            .WithMessage("*does not support Source-aware Character building*");
    }

    private static (ContentPackDocument Document, ContentPack Content) Interpret(string json)
    {
        var interpreter = new ContentPackInterpreter();
        var document = Reader().Read(json);
        return (document, interpreter.Interpret(document));
    }

    private static ContentPackReader Reader()
    {
        return new(new RulesetContentRegistry([new ContentPackInterpreter()]));
    }

    private static byte[] ReadEmbeddedBytes()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
