using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.Core.Content.Rules;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Content;

[TestClass]
public sealed class CommonComponentInterpretationTests
{
    [TestMethod]
    public void Interpret_ProjectsDndModelsFromAttachedCommonComponents()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var document = reader.Read("""
            {"format":"starlights-content/1","id":"demo","version":"1.0.0","name":"Demo",
             "licence":"MIT","attribution":"Synthetic component interpretation fixture.",
             "elements":[
               {"id":"demo:feature:root","name":"Root","type":"feature","ruleset":"DND5E5",
                "description":"Shared description.",
                "requirement":{"subject":"character-level","atLeast":2},
                "sheet":{"values":{"bonus":1,"label":{"kind":"text","value":"Ready"}},
                         "entries":[{"id":"reminder","name":"{{label}}","description":"+{{bonus}}","usage":"Once"}]},
                "sorting":4,
                "rules":[]}
             ]}
            """);

        // act
        var common = document.Elements.Values.Single();
        var element = interpreter.Interpret(document).Elements.Values.Single();

        // assert
        common.GetComponent<ContentDescriptionComponent>().Should().NotBeNull();
        common.GetComponent<ContentRulesComponent>().Should().NotBeNull();
        common.GetComponent<ContentRequirementComponent>().Should().NotBeNull();
        common.GetComponent<ContentSheetComponent>().Should().NotBeNull();
        element.Components.Should().Equal(common.Components);
        element.Requirement.Should().BeOfType<MinimumLevelRequirement>()
            .Which.Requirement.Minimum.Should().Be(2);
        element.Entries.Single().Should().Be(new SheetEntry("{{label}}", "+{{bonus}}", "Once", "reminder"));
        element.SheetValues["label"].Should().Be(new SheetValue("text", "Ready"));
        element.GetComponent<ContentSortingComponent>()!.Order.Should().Be(4);
    }

    [TestMethod]
    public void Interpret_KeepsEmptyAndOmittedSheetTextDistinctUntilDndProjection()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var document = reader.Read("""
            {"format":"starlights-content/1","id":"demo","version":"1.0.0","name":"Demo",
             "licence":"MIT","attribution":"Synthetic sheet distinction fixture.",
             "elements":[
               {"id":"demo:feature:root","name":"Root","type":"feature","ruleset":"DND5E5",
                "sheet":{"entries":[
                  {"id":"empty","name":"","description":"","usage":""},
                  {"id":"omitted"}
                ]},
                "rules":[]}
             ]}
            """);

        // act
        var shared = document.Elements.Values.Single().GetComponent<ContentSheetComponent>()!;
        var entries = interpreter.Interpret(document).Elements.Values.Single().Entries;

        // assert
        shared.Entries[0].Name.Should().BeEmpty();
        shared.Entries[0].Description.Should().BeEmpty();
        shared.Entries[0].Usage.Should().BeEmpty();
        shared.Entries[1].Name.Should().BeNull();
        shared.Entries[1].Description.Should().BeNull();
        shared.Entries[1].Usage.Should().BeNull();
        entries.Should().Equal(
            new SheetEntry("Root", null, null, "empty"),
            new SheetEntry("Root", null, null, "omitted"));
    }
}
