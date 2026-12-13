using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;

namespace Modules.Rulesets.Tests.Content;

[TestClass]
public sealed class ComponentRegistrationTests
{
    private const string _flavorPack = """
        {
          "format": "starlights-content/1",
          "id": "demo",
          "version": "0.1.0",
          "name": "Demo Pack",
          "licence": "CC-BY-4.0",
          "attribution": "Original Starlights demo fixture for component registration tests.",
          "elements": [
            {
              "id": "demo:feature:steady-hand",
              "name": "Steady Hand",
              "type": "feature",
              "ruleset": "DEMO",
              "description": "Your careful training helps you keep your balance.",
              "flavor": "Smells faintly of chalk.",
              "rules": []
            }
          ]
        }
        """;

    [TestMethod]
    public void Read_LoadsARegisteredExtensionComponentWithoutCoreChanges()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new DemoRulesetRegistration()]),
            new ContentElementComponentReaders(new FlavorComponentReader()));

        // act
        var document = reader.Read(_flavorPack);

        // assert
        var element = document.Elements.Values.Single();
        element.GetComponent<FlavorComponent>()!.Text.Should().Be("Smells faintly of chalk.");
        element.GetComponent<ContentDescriptionComponent>().Should().NotBeNull();
        var validate = document.ValidateInterpretationEnvelope;
        validate.Should().NotThrow();
    }

    [TestMethod]
    public void ValidateInterpretationEnvelope_RejectsAnUnregisteredComponentField()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new DemoRulesetRegistration()]));

        // act
        var document = reader.Read(_flavorPack);

        // assert
        var validate = document.ValidateInterpretationEnvelope;
        validate.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Construction_RejectsADuplicateFieldClaim()
    {
        // arrange
        var registry = new RulesetContentRegistry([new DemoRulesetRegistration()]);

        // act
        var duplicateExtension = () => new ContentPackReader(registry,
            new ContentElementComponentReaders(new FlavorComponentReader(), new FlavorComponentReader()));
        var duplicateCommon = () => new ContentPackReader(registry,
            new ContentElementComponentReaders(new ClaimingComponentReader("description")));

        // assert
        duplicateExtension.Should().Throw<InvalidOperationException>();
        duplicateCommon.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow("rules")]
    [DataRow("requirement")]
    [DataRow("sheet")]
    [DataRow("sorting")]
    public void Construction_RejectsAReservedBaseOrCommonFieldClaim(string field)
    {
        // arrange
        var registry = new RulesetContentRegistry([new DemoRulesetRegistration()]);

        // act
        var reservedClaim = () => new ContentPackReader(registry,
            new ContentElementComponentReaders(new ClaimingComponentReader(field)));

        // assert
        reservedClaim.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void UnconfiguredHost_ResolvesAReaderThatKeepsCommonComponents()
    {
        // arrange
        var services = new ServiceCollection();
        services.AddSingleton<IRulesetContentRegistration>(new DemoRulesetRegistration());
        services.AddSingleton<RulesetContentRegistry>();
        services.AddSingleton<ContentPackReader>();
        using var provider = services.BuildServiceProvider();
        var json = _flavorPack.Replace("\"flavor\": \"Smells faintly of chalk.\",", string.Empty,
            StringComparison.Ordinal);

        // act
        var document = provider.GetRequiredService<ContentPackReader>().Read(json);

        // assert
        document.Elements.Values.Single().GetComponent<ContentDescriptionComponent>().Should().NotBeNull();
    }

    private sealed class DemoRulesetRegistration : IRulesetContentRegistration
    {
        public string RulesetId => "DEMO";
    }

    private sealed record FlavorComponent(string Text) : IContentElementComponent;

    private sealed class FlavorComponentReader : IContentElementComponentReader
    {
        public string FieldName => "flavor";

        public IContentElementComponent Read(JsonElement value)
        {
            return value.ValueKind == JsonValueKind.String
                ? new FlavorComponent(value.GetString()!)
                : throw new InvalidOperationException("The demo flavor declaration is invalid.");
        }
    }

    private sealed class ClaimingComponentReader(string fieldName) : IContentElementComponentReader
    {
        public string FieldName => fieldName;

        public IContentElementComponent Read(JsonElement value)
        {
            throw new InvalidOperationException("This reader only claims a field.");
        }
    }
}
