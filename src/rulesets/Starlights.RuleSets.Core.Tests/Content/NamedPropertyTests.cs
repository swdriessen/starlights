using System.Text.Json;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Tests.Content;

[TestClass]
public sealed class NamedPropertyTests
{
    [TestMethod]
    public void Read_DispatchesToTheSelectedOwnersReader()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry(
        [
            new Registration("FIRST", [new NoteReader("first")]),
            new Registration("SECOND", [new NoteReader("second")])
        ]));

        // act
        var document = reader.Read(Pack("SECOND"));

        // assert
        document.Elements.Values.Single().GetComponent<NoteComponent>()!.Text.Should().Be("second:hello");
    }

    [TestMethod]
    public void Read_RejectsAnUnregisteredNamedPropertyInsteadOfUsingAnotherOwner()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry(
        [
            new Registration("FIRST", [new NoteReader("first")]),
            new Registration("SECOND", [])
        ]));

        // act
        var read = () => reader.Read(Pack("SECOND"));

        // assert
        read.Should().Throw<InvalidOperationException>().WithMessage("*SECOND*note*");
    }

    [TestMethod]
    public void Registration_RejectsDuplicateNamedPropertyReaders()
    {
        // arrange
        var owner = new Registration("DEMO", [new NoteReader("one"), new NoteReader("two")]);

        // act
        var register = () => new RulesetContentRegistry([owner]);

        // assert
        register.Should().Throw<InvalidOperationException>().WithMessage("*distinct*");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    public void Registration_RejectsBlankNamedPropertyClaims(string name)
    {
        // arrange
        var owner = new Registration("DEMO", [new NoteReader("one", name)]);

        // act
        var register = () => new RulesetContentRegistry([owner]);

        // assert
        register.Should().Throw<InvalidOperationException>().WithMessage("*nonblank*");
    }

    [TestMethod]
    public void Registration_SnapshotsPropertyReaderClaims()
    {
        // arrange
        var readers = new List<IContentElementComponentReader> { new NoteReader("original") };
        var registry = new RulesetContentRegistry([new Registration("DEMO", readers)]);
        readers.Clear();
        var reader = new ContentPackReader(registry);

        // act
        var document = reader.Read(Pack("DEMO"));

        // assert
        document.Elements.Values.Single().GetComponent<NoteComponent>()!.Text.Should().Be("original:hello");
    }

    private static string Pack(string owner)
    {
        return $$"""
            {
              "format": "starlights-content/1", "id": "demo", "version": "0.1.0",
              "name": "Demo", "licence": "MIT", "attribution": "Original synthetic fixture.",
              "elements": [{
                "id": "demo:feature:note", "name": "Note", "type": "feature",
                "ruleset": "{{owner}}", "properties": {"note": "hello"}, "rules": []
              }]
            }
            """;
    }

    private sealed class Registration(string rulesetId, IReadOnlyList<IContentElementComponentReader> readers)
        : IRulesetContentPropertyRegistration
    {
        public string RulesetId => rulesetId;

        public IReadOnlyList<IContentElementComponentReader> PropertyReaders => readers;
    }

    private sealed record NoteComponent(string Text) : IContentElementComponent;

    private sealed class NoteReader(string prefix, string fieldName = "note") : IContentElementComponentReader
    {
        public string FieldName => fieldName;

        public IContentElementComponent Read(JsonElement value)
        {
            return new NoteComponent($"{prefix}:{value.GetString()}");
        }
    }
}
