using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterChoiceIdentityTests
{
    private static readonly Guid _entry = Guid.Parse("11111111-1111-4111-8111-111111111111");

    [TestMethod]
    public void SelectionRoundTripsAnOrderedUtf8TupleWithoutCollisions()
    {
        var selection = FighterChoiceIdentity.Selection(_entry, ["fighter", "level:4", "é/🔥"], "asi");
        FighterChoiceIdentity.TryReadSelection(selection, out var origin).Should().BeTrue();
        origin!.EntryId.Should().Be(_entry);
        origin.GrantPath.Should().Equal("fighter", "level:4", "é/🔥");
        origin.DecisionId.Should().Be("asi");
        FighterChoiceIdentity.Selection(_entry, ["fighter", "level:4", "é/🔥"], "asi").Should().Be(selection);
        FighterChoiceIdentity.Selection(_entry, ["fighter", "level:4", "é", "🔥"], "asi").Should().NotBe(selection);
        FighterChoiceIdentity.Selection(_entry, ["fighter", "é/🔥", "level:4"], "asi").Should().NotBe(selection);
        FighterChoiceIdentity.Selection(_entry, ["fighter", "level:4", "é/🔥"], "asi2").Should().NotBe(selection);
        FighterChoiceIdentity.Selection(Guid.NewGuid(), ["fighter", "level:4", "é/🔥"], "asi").Should().NotBe(selection);
    }

    [TestMethod]
    public void AnswerOccurrencesAreDistinctAcrossAnswersAndParents()
    {
        var first = FighterChoiceIdentity.Answer(_entry, ["fighter", "level:4"], "advancement", "feat:asi");
        first.Should().Be(FighterChoiceIdentity.Answer(_entry, ["fighter", "level:4"], "advancement", "feat:asi"));
        first.Should().NotBe(FighterChoiceIdentity.Answer(_entry, ["fighter", "level:6"], "advancement", "feat:asi"));
        first.Should().NotBe(FighterChoiceIdentity.Answer(_entry, ["fighter", "level:4"], "advancement", "feat:grappler"));
        first.Should().NotBe(FighterChoiceIdentity.Selection(_entry, ["fighter", "level:4"], "advancement"));
        FighterChoiceIdentity.TryReadSelection(first, out _).Should().BeFalse();
    }

    [TestMethod]
    public void RejectsMalformedAndNoncanonicalSelectionEncodings()
    {
        var valid = FighterChoiceIdentity.Selection(_entry, ["fighter", "level:4"], "advancement");
        foreach (var invalid in new[] { "", "other", valid + "=", valid + "!", valid[..^1], valid + "AA" })
        {
            FighterChoiceIdentity.TryReadSelection(invalid, out _).Should().BeFalse();
        }

        Action empty = () => FighterChoiceIdentity.Selection(Guid.Empty, ["fighter"], "advancement");
        Action noPath = () => FighterChoiceIdentity.Selection(_entry, [], "advancement");
        Action blank = () => FighterChoiceIdentity.Selection(_entry, [" "], "advancement");
        empty.Should().Throw<ArgumentException>();
        noPath.Should().Throw<ArgumentException>();
        blank.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void RejectsNoncanonicalUuidAndInvalidUtf8InsideOtherwiseValidPayloads()
    {
        const string prefix = "dnd5e5-s1.";
        var id = FighterChoiceIdentity.Selection(
            Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"), ["fighter"], "advancement");
        var encoded = id[prefix.Length..];
        var bytes = Convert.FromBase64String(encoded.Replace('-', '+').Replace('_', '/')
            .PadRight((encoded.Length + 3) / 4 * 4, '='));
        string Encode(byte[] payload) => prefix + Convert.ToBase64String(payload).TrimEnd('=')
            .Replace('+', '-').Replace('/', '_');
        bytes[4] = (byte)'A';
        FighterChoiceIdentity.TryReadSelection(Encode(bytes), out _).Should().BeFalse();
        bytes[4] = 0xff;
        FighterChoiceIdentity.TryReadSelection(Encode(bytes), out _).Should().BeFalse();
    }
}
