using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class AuthoredHitPointPreviewPayloadTests
{
    [TestMethod]
    public void StrictPayload_RoundTripsAndRejectsDuplicateUnknownOrMissingFields()
    {
        var binding = new CharacterContentBinding("test-pack", "1.0.0", "test:character");
        var operation = Guid.NewGuid();
        var entry = Guid.NewGuid();
        var intent = new AuthoredHitPointPreviewPayload.RequestIntent(operation, 3, binding, entry, 2,
            [new(2, "application-roll", null)]);
        var payload = new AuthoredHitPointPreviewPayload(1, Guid.NewGuid(), Guid.NewGuid(), "DND5E5",
            binding, new string('A', 64), operation, 3, entry, "test:class", "test:selection",
            "test:grant", "test:gain", 2, intent, [new(Guid.NewGuid(), 2, "application-roll", 7)]);
        var json = payload.Serialize();
        var read = AuthoredHitPointPreviewPayload.Deserialize(json);
        read.CharacterId.Should().Be(payload.CharacterId);
        read.OriginalIntent.NewGains.Should().Equal(intent.NewGains);
        read.Gains.Should().Equal(payload.Gains);
        read.FingerprintIntent().GetProperty("newGains")[0].GetProperty("rawInput").ValueKind
            .Should().Be(JsonValueKind.Null);

        foreach (var invalid in new[]
        {
            json.Replace("\"version\":1", "\"version\":1,\"version\":1", StringComparison.Ordinal),
            json.Replace("\"version\":1", "\"version\":1,\"unexpected\":0", StringComparison.Ordinal),
            json.Replace("\"rawInput\":null", "\"rawInput\":null,\"rawInput\":1", StringComparison.Ordinal),
            json.Replace("\"rawInput\":null", "\"notRawInput\":null", StringComparison.Ordinal)
        })
        {
            Action parse = () => AuthoredHitPointPreviewPayload.Deserialize(invalid);
            parse.Should().Throw<JsonException>();
        }
    }
}
