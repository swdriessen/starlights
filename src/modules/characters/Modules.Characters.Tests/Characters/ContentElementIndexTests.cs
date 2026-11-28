using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ContentElementIndexTests
{
    [TestMethod]
    public void Builder_UsesOrdinalExactLookup()
    {
        var builder = new ContentElementIndex<string>.Builder();
        builder.TryAdd("Ability:Strength", "upper").Should().BeTrue();
        builder.TryAdd("ability:strength", "lower").Should().BeTrue();
        var index = builder.Build();

        index["Ability:Strength"].Should().Be("upper");
        index["ability:strength"].Should().Be("lower");
        index.TryGetValue("ABILITY:STRENGTH", out _).Should().BeFalse();
    }

    [TestMethod]
    public void Builder_RejectsAnExactDuplicateAndRetainsTheOriginalValue()
    {
        var builder = new ContentElementIndex<string>.Builder();

        builder.TryAdd("ability:strength", "first").Should().BeTrue();
        builder.TryAdd("ability:strength", "second").Should().BeFalse();
        var index = builder.Build();

        index.Should().ContainSingle();
        index["ability:strength"].Should().Be("first");
    }
}
