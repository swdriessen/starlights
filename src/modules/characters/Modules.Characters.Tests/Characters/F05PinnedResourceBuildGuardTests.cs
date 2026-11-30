using System.Security.Cryptography;
using System.Xml.Linq;
using AwesomeAssertions;
using Starlights.Application.Content;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05PinnedResourceBuildGuardTests
{
    [TestMethod]
    [DataRow("srd-5.2.1-f05.json", "1.0.0", "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D")]
    [DataRow("srd-5.2.1-f05-1.1.0.json", "1.1.0", "F71B71F81E55BE47B72C326DC2AFC2176563427EF26507E91A5E1F91418FD1A4")]
    [DataRow("srd-5.2.1-f05-1.2.0.json", "1.2.0", "565BA5627FAA8B1F107E82B9882A230DE18AE9031BCAFBD65C03EBF667F82E04")]
    [DataRow("srd-5.2.1-f05-1.3.0.json", "1.3.0", "5ABCD0A39402AFCF3E96C0F7F76EFB89BCA254D7D9F87F594DA951BB91259E59")]
    public void GuardedSourceEmbeddedStreamAndReaderAgree(string fileName, string version, string expected)
    {
        var project = FindProject();
        var guards = XDocument.Load(project).Descendants("_F05PinnedResource").ToArray();
        guards.Should().HaveCount(4);
        guards.Single(item => item.Attribute("Include")!.Value.Replace('\\', '/')
            == $"Content/{fileName}").Attribute("ExpectedSha256")!.Value.Should().Be(expected);

        var source = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(project)!, "Content", fileName));
        Convert.ToHexString(SHA256.HashData(source)).Should().Be(expected);

        using var embedded = typeof(Ruleset).Assembly.GetManifestResourceStream(
            $"Starlights.RuleSets.DND5E5.Content.{fileName}");
        embedded.Should().NotBeNull();
        using var buffer = new MemoryStream();
        embedded!.CopyTo(buffer);
        var bytes = buffer.ToArray();
        bytes.Should().Equal(source);
        Convert.ToHexString(SHA256.HashData(bytes)).Should().Be(expected);

        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        using var stream = new MemoryStream(bytes);
        var document = reader.Read(stream);
        document.Id.Should().Be("srd-5.2.1-f05");
        document.Version.Should().Be(version);
        document.RawPackSha256.Should().Be(expected);
    }

    [TestMethod]
    public void ExistingHostDescriptorsAgreeWithGuardedHashes()
    {
        var guards = XDocument.Load(FindProject()).Descendants("_F05PinnedResource")
            .ToDictionary(item => item.Attribute("Include")!.Value.Replace('\\', '/'),
                item => item.Attribute("ExpectedSha256")!.Value);
        guards["Content/srd-5.2.1-f05.json"]
            .Should().Be(F05CharacterAdvancementContent.RequiredBinding.ExpectedRawPackSha256);
        guards["Content/srd-5.2.1-f05-1.1.0.json"]
            .Should().Be(F05CharacterAdvancementContent.SuccessorRequiredBinding.ExpectedRawPackSha256);
        guards["Content/srd-5.2.1-f05-1.2.0.json"]
            .Should().Be(F05CharacterAdvancementContent.WeaponRequiredBinding.ExpectedRawPackSha256);
        guards["Content/srd-5.2.1-f05-1.3.0.json"]
            .Should().Be(F05CharacterAdvancementContent.FighterSuccessorRequiredBinding.ExpectedRawPackSha256);
    }

    private static string FindProject()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var project = Path.Combine(directory.FullName, "src", "rulesets", "Starlights.RuleSets.DND5E5",
                "Starlights.RuleSets.DND5E5.csproj");
            if (File.Exists(project))
            {
                return project;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The DND ruleset project was not found.");
    }
}
