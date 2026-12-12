using System.Security.Cryptography;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05SuccessorContentArtifactTests
{
    private const string _retiredDigest = "F71B71F81E55BE47B72C326DC2AFC2176563427EF26507E91A5E1F91418FD1A4";
    private const string _currentDigest = "3281420A7B3F4AB36334D3474F88143CD0A83E4AB9FBFE67E889284EFFE7FEFD";
    private const string _contentDirectory = "src/rulesets/Starlights.RuleSets.DND5E5/Content";

    [TestMethod]
    public void RetiredArtifactRemainsBytePinnedButIsRejectedByTheCurrentInterpreter()
    {
        var bytes = File.ReadAllBytes(ContentPath("srd-5.2.1-f05-1.1.0.json"));
        Convert.ToHexString(SHA256.HashData(bytes)).Should().Be(_retiredDigest);
        using var stream = new MemoryStream(bytes);
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream);

        document.Id.Should().Be("srd-5.2.1-f05");
        document.Version.Should().Be("1.1.0");
        document.RawPackSha256.Should().Be(_retiredDigest);
        Action interpret = () => interpreter.Interpret(document);
        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void CurrentAuthoredPackStillLoadsTypedFeatDeclarationsWithoutLegacyFields()
    {
        var bytes = File.ReadAllBytes(ContentPath("srd-5.2.1-fighter-authored-1.8.0.json"));
        Convert.ToHexString(SHA256.HashData(bytes)).Should().Be(_currentDigest);
        using var stream = new MemoryStream(bytes);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));

        pack.Elements["srd521:general-feat:ability-score-improvement"]
            .Property<FeatDefinitionProperty>()!.AbilityIncrease!.Maximum.Should().Be(20);
        pack.Elements["srd521:fighting-style:archery"].Property<FeatDefinitionProperty>()!.Effects
            .Should().ContainSingle().Which.Should().BeOfType<FeatDefinitionProperty.RangedWeaponAttackBonus>();
        pack.Elements["srd521:epic-boon:combat-prowess"].Property<FeatDefinitionProperty>()!
            .Repeat.Kind.Should().Be("once");
        pack.Elements.Values.Where(element => element.Type is "general-feat" or "fighting-style" or "epic-boon")
            .Should().OnlyContain(element => element.Property<FeatDefinitionProperty>() != null);
    }

    private static string ContentPath(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, _contentDirectory, file);
            if (File.Exists(path))
            {
                return path;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("The assigned source content file was not found.", file);
    }
}
