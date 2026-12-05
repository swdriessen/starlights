using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.DND5E5.Building;

namespace Modules.Characters.Integration.Tests.ContentMigration;

/// <summary>Rejects ambiguous schema authority before either migrated or legacy decoding can run.</summary>
[TestClass]
public sealed class FighterAdvancementVersionAmbiguityTests(TestContext testContext)
{
    [TestMethod]
    [DataRow("5", "4", false, "Version")]
    [DataRow("4", "5", false, "Version")]
    [DataRow("5", "5", false, "Version")]
    [DataRow("4", "4", false, "Version")]
    [DataRow("5", "null", false, "Version")]
    [DataRow("null", "5", false, "Version")]
    [DataRow("5", "\"5\"", false, "Version")]
    [DataRow("\"5\"", "4", false, "Version")]
    [DataRow("5", "{}", false, "Version")]
    [DataRow("{}", "5", false, "Version")]
    [DataRow("5", "4", false, "\\u0056ersion")]
    [DataRow("5", "4", true, "Version")]
    public async Task DuplicateVersion_RejectsBeforeDispatch_InProductionDecoderAndBothStoresWithoutWrites(
        string firstValue, string lastValue, bool sqlServer, string lastName)
    {
        // arrange: genuine v5 metadata must never be discarded by selecting a legacy schema.
        await using var fixture = await PersistedFighterV5Fixture.CreateAsync(sqlServer, testContext.CancellationToken);
        var original = await fixture.JsonAsync(testContext.CancellationToken);
        var duplicate = $"\"Version\":{firstValue},\"{lastName}\":{lastValue}";
        var json = original.Replace("\"Version\":5", duplicate, StringComparison.Ordinal);
        json.Should().NotBe(original);
        await fixture.ReplaceAsync(json, testContext.CancellationToken);
        var before = await fixture.Storage.SnapshotAsync(testContext.CancellationToken);

        // act/assert: the same explicit JSON error precedes schema dispatch in every read boundary.
        using var document = JsonDocument.Parse(json);
        var advancementJson = document.RootElement.GetProperty("Facts").GetProperty("Advancement").GetRawText();
        Action defaultConverter = () => JsonSerializer.Deserialize<FighterAdvancementFacts>(advancementJson);
        defaultConverter.Should().Throw<JsonException>().WithMessage("*repeat*Version*");
        Action decode = () => fixture.Ruleset.DeserializePersistedComposition(json);
        decode.Should().Throw<JsonException>().WithMessage("*repeat*Version*");
        var build = () => fixture.Builds.GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var edit = () => fixture.Edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var buildFailure = await build.Should().ThrowAsync<InvalidCharacterStateException>();
        var editFailure = await edit.Should().ThrowAsync<InvalidCharacterStateException>();
        buildFailure.Which.InnerException.Should().BeOfType<JsonException>().Which.Message.Should().Contain("Version");
        editFailure.Which.InnerException.Should().BeOfType<JsonException>().Which.Message.Should().Contain("Version");
        (await fixture.Storage.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }
}
