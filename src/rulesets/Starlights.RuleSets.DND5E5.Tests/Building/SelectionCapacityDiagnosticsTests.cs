using AwesomeAssertions;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class SelectionCapacityDiagnosticsTests
{
    [TestMethod]
    [DataRow(ProgressionSelectionCountReason.MissingProgression, "decision.capacity-missing-progression")]
    [DataRow(ProgressionSelectionCountReason.InvalidProgression, "decision.capacity-invalid-progression")]
    [DataRow(ProgressionSelectionCountReason.NoApplicableThreshold, "decision.capacity-no-threshold")]
    public void UnavailableCapacityPreservesStructuredReason(ProgressionSelectionCountReason reason, string code)
    {
        // arrange
        var selection = new Selection("character/class/choices", "Choices", null, [], [], false, "character/class")
        {
            Declaration = new SelectionContentRule("choices", "feature", [], 1)
            {
                CountResolution = new(null, reason)
            }
        };

        // act
        var diagnostic = BuildRules.CapacityUnavailable(selection);

        // assert
        diagnostic.Code.Should().Be(code);
        diagnostic.Subject.Id.Should().Be(selection.Id);
    }
}
