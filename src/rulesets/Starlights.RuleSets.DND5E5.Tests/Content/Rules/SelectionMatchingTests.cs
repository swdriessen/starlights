using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Content.Rules;

[TestClass]
public sealed class SelectionMatchingTests
{
    private const string _selector = """
        {"any":[{"all":[{"type":"subclass"},{"tag":"fighter"},{"not":{"tag":"excluded"}}]},
                {"ids":["demo:other","demo:other"]}]}
        """;

    [TestMethod]
    public void Interpret_AndPreview_UseTheSamePredicateForTheCompletePack()
    {
        // arrange
        var pack = Load(_selector);
        var selection = pack.Elements["demo:root"].Rules.Single();

        // act
        var preview = pack.PreviewSelection(selection.Expression);
        var production = pack.Elements.Values.Where(element => ContentPack.Matches(selection, element))
            .Select(element => element.Id).ToArray();

        // assert
        preview.IsSuccess.Should().BeTrue();
        preview.PackId.Should().Be("demo-pack");
        preview.Version.Should().Be("2.0.0");
        preview.Matches.Select(match => match.Id).Should().BeEquivalentTo("demo:chosen", "demo:other");
        preview.Matches.Select(match => match.Id).Should().BeEquivalentTo(production);
        pack.Elements["demo:chosen"].Tags.Should().Equal("fighter", "fighter");
        preview.Matches.Single(match => match.Id == "demo:other").Name.Should().Be("Other");
    }

    [TestMethod]
    public void Preview_ReportsMissingIdsInShortCircuitedAndNegatedBranches()
    {
        // arrange
        var pack = Load(_selector);
        using var json = JsonDocument.Parse("""
            {"any":[{"type":"subclass"},{"ids":["demo:missing"]},
                    {"not":{"ids":["demo:absent","demo:missing"]}}]}
            """);
        var expression = SelectionExpression.Read(json.RootElement);

        // act
        var preview = pack.PreviewSelection(expression);

        // assert
        preview.IsSuccess.Should().BeFalse();
        preview.Matches.Should().BeEmpty();
        preview.MissingIds.Should().Equal("demo:missing", "demo:absent");
    }

    [TestMethod]
    public void Preview_IdentifiesTheBundledLevelOneReferencePack()
    {
        // arrange
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream);
        var pack = interpreter.Interpret(document);
        using var json = JsonDocument.Parse("""{"type":"class"}""");

        // act
        var preview = pack.PreviewSelection(SelectionExpression.Read(json.RootElement));

        // assert
        preview.IsSuccess.Should().BeTrue();
        preview.PackId.Should().Be("srd-5.2.1");
        preview.Version.Should().Be("0.2.0");
        preview.Matches.Should().Contain(match => match.Id == "srd521:class:fighter");
    }

    [TestMethod]
    public void Preview_PreservesDeclarationOrderWhenEveryCandidateIsUnsorted()
    {
        // arrange
        var pack = Load("""{"type":"subclass"}""");

        // act
        var matches = pack.PreviewSelection(pack.Elements["demo:root"].Rules.Single().Expression).Matches;

        // assert
        matches.Select(match => match.Id).Should().Equal("demo:chosen", "demo:excluded", "demo:case");
    }

    [TestMethod]
    public void PreviewAndBuild_PutSortedCandidatesBeforeUnsortedCandidates()
    {
        // arrange
        var json = WithSorting("""{"type":"subclass"}""",
            ("demo:excluded", 2));
        var pack = LoadJson(json);
        var facts = new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, int>(), [],
            null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["one", "two"]);
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        var rules = new BuildRules(pack, new("demo-pack", "2.0.0", "demo:root"));

        // act
        var preview = pack.PreviewSelection(pack.Elements["demo:root"].Rules.Single().Expression);
        var selection = rules.View(composition).Selections.Single();

        // assert
        preview.Matches.Select(match => match.Id).Should().Equal("demo:excluded", "demo:chosen", "demo:case");
        selection.Options.Select(option => option.Id).Should().Equal("demo:excluded", "demo:chosen", "demo:case");
    }

    [TestMethod]
    public void Preview_UsesNumericOrderThenOrdinalIdentityForSortedTies()
    {
        // arrange
        var pack = LoadJson(WithSorting("""{"type":"subclass"}""",
            ("demo:chosen", 3), ("demo:excluded", 1), ("demo:case", 1)));

        // act
        var matches = pack.PreviewSelection(pack.Elements["demo:root"].Rules.Single().Expression).Matches;

        // assert
        matches.Select(match => match.Id).Should().Equal("demo:case", "demo:excluded", "demo:chosen");
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("\"fighter\"")]
    [DataRow("[null]")]
    [DataRow("[\" \"]")]
    [DataRow("[3]")]
    public void Read_RejectsMalformedTags(string tags)
    {
        // arrange
        var json = Pack(_selector).Replace("\"tags\":[\"fighter\",\"fighter\"]", $"\"tags\":{tags}");
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));

        // act
        var read = () => reader.Read(json);

        // assert
        read.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Interpret_RejectsMissingNestedReferenceEvenWhenAnotherBranchMatches()
    {
        // arrange
        const string selector = """{"any":[{"type":"subclass"},{"not":{"ids":["demo:missing"]}}]}""";

        // act
        var load = () => Load(selector);

        // assert
        load.Should().Throw<InvalidOperationException>().WithMessage("*demo:missing*");
    }

    [TestMethod]
    [DataRow("""{"type":"subclass"}""", "demo:excluded", true)]
    [DataRow("""{"ids":["demo:other"]}""", "demo:other", true)]
    [DataRow("""{"ids":["demo:other"]}""", "demo:chosen", false)]
    public void Interpret_PreservesLegacyProductionMatching(string selector, string id, bool expected)
    {
        // arrange
        var pack = Load(selector);
        var selection = pack.Elements["demo:root"].Rules.Single();

        // act
        var actual = ContentPack.Matches(selection, pack.Elements[id]);

        // assert
        actual.Should().Be(expected);
    }

    [TestMethod]
    public void Copy_UpdatesProductionMatchingForChangedLegacySelectors()
    {
        // arrange
        var typePack = Load("""{"type":"subclass"}""");
        var typeRule = typePack.Elements["demo:root"].Rules.Single();
        var idsPack = Load("""{"ids":["demo:other"]}""");
        var idsRule = idsPack.Elements["demo:root"].Rules.Single();
        var compoundPack = Load(_selector);
        var compoundRule = compoundPack.Elements["demo:root"].Rules.Single();

        // act
        var changedType = typeRule with { OptionType = "feature" };
        var changedIds = idsRule with { OptionIds = ["demo:chosen"] };
        var unchangedCompound = compoundRule with { Id = "copied" };
        var changedCompound = compoundRule with { OptionType = "feature" };

        // assert
        ContentPack.Matches(typeRule, typePack.Elements["demo:chosen"]).Should().BeTrue();
        ContentPack.Matches(changedType, typePack.Elements["demo:chosen"]).Should().BeFalse();
        ContentPack.Matches(changedType, typePack.Elements["demo:other"]).Should().BeTrue();
        ContentPack.Matches(idsRule, idsPack.Elements["demo:other"]).Should().BeTrue();
        ContentPack.Matches(changedIds, idsPack.Elements["demo:chosen"]).Should().BeTrue();
        ContentPack.Matches(changedIds, idsPack.Elements["demo:other"]).Should().BeFalse();
        changedIds.Expression.ExplicitIds.Should().Equal("demo:chosen");
        idsPack.PreviewSelection(changedIds.Expression).Matches.Select(match => match.Id)
            .Should().Equal("demo:chosen");
        ContentPack.Matches(unchangedCompound, compoundPack.Elements["demo:chosen"]).Should().BeTrue();
        ContentPack.Matches(changedCompound, compoundPack.Elements["demo:chosen"]).Should().BeFalse();
        ContentPack.Matches(changedCompound, compoundPack.Elements["demo:other"]).Should().BeTrue();
    }

    [TestMethod]
    public void Interpret_RejectsUnsupportedRootFieldsRatherThanIgnoringDependencies()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var json = Pack(_selector).Replace("\"elements\":[", "\"dependencies\":[],\"elements\":[");
        var document = reader.Read(json);

        // act
        var interpret = () => interpreter.Interpret(document);

        // assert
        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Build_ProjectsAndAppliesOnlyMatchingChoices()
    {
        // arrange
        var pack = Load(_selector);
        var binding = new CharacterContentBinding("demo-pack", "2.0.0", "demo:root");
        var rules = new BuildRules(pack, binding);
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"),
            new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, int>(), [],
                null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["one", "two"]));

        // act
        var selection = rules.View(composition).Selections.Single();
        var updated = rules.RecordChoice(composition, selection.Id, ["demo:chosen"]);
        var invalid = () => rules.RecordChoice(composition, selection.Id, ["demo:excluded"]);

        // assert
        selection.Options.Select(option => option.Id).Should().BeEquivalentTo("demo:chosen", "demo:other");
        var updatedSelections = rules.View(updated).Selections;
        updatedSelections.Single(item => item.Id == selection.Id).Answers.Should().Equal("demo:chosen");
        updatedSelections.Should().Contain(item => item.Id.EndsWith("/demo:chosen/child", StringComparison.Ordinal));
        invalid.Should().Throw<ArgumentException>();
    }

    private static ContentPack Load(string selector)
    {
        return LoadJson(Pack(selector));
    }

    private static ContentPack LoadJson(string json)
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        return interpreter.Interpret(reader.Read(json));
    }

    private static string WithSorting(string selector, params (string Id, double Order)[] sorting)
    {
        var document = JsonNode.Parse(Pack(selector))!;
        var elements = document["elements"]!.AsArray();
        foreach (var (id, order) in sorting)
        {
            elements.Single(element => element!["id"]!.GetValue<string>() == id)!["sorting"] = order;
        }

        return document.ToJsonString();
    }

    private static string Pack(string selector)
    {
        return $$"""
        {"format":"starlights-content/1","id":"demo-pack","version":"2.0.0","name":"Demo",
         "licence":"MIT","attribution":"Synthetic fixture",
         "sources":[{"id":"one","name":"One"},{"id":"two","name":"Two"}],
         "elements":[
           {"id":"demo:root","name":"Root","type":"character","ruleset":"DND5E5","source":"one",
            "rules":[{"id":"choose","kind":"selection","options":{{selector}}}]},
           {"id":"demo:chosen","name":"Chosen","type":"subclass","ruleset":"DND5E5","source":"one",
            "tags":["fighter","fighter"],
            "rules":[{"id":"child","kind":"selection","options":{"ids":["demo:other"]} }]},
           {"id":"demo:excluded","name":"Excluded","type":"subclass","ruleset":"DND5E5","source":"two",
            "tags":["fighter","excluded"],"rules":[]},
           {"id":"demo:case","name":"Case","type":"subclass","ruleset":"DND5E5","source":"two",
            "tags":["Fighter"],"rules":[]},
           {"id":"demo:other","name":"Other","type":"feature","ruleset":"DND5E5","source":"two","rules":[]}
         ]}
        """;
    }
}
