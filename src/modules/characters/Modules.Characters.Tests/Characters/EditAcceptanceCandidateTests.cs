using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class EditAcceptanceCandidateTests
{
    [TestMethod]
    public void Create_ValidOperation_UsesTheNextRevision()
    {
        // arrange
        var operationId = Guid.NewGuid();

        // act
        var candidate = EditAcceptanceCandidate.Create(operationId, long.MaxValue - 1);

        // assert
        candidate.OperationId.Should().Be(operationId);
        candidate.ExpectedRevision.Should().Be(long.MaxValue - 1);
        candidate.AcceptedRevision.Should().Be(long.MaxValue);
    }

    [TestMethod]
    public void Create_InvalidOperationOrRevision_RejectsCandidate()
    {
        // arrange
        var operationId = Guid.NewGuid();

        // act
        Action emptyOperation = () => EditAcceptanceCandidate.Create(Guid.Empty, 0);
        Action negativeRevision = () => EditAcceptanceCandidate.Create(operationId, -1);
        Action overflowingRevision = () => EditAcceptanceCandidate.Create(operationId, long.MaxValue);

        // assert
        emptyOperation.Should().Throw<ArgumentException>();
        negativeRevision.Should().Throw<ArgumentOutOfRangeException>();
        overflowingRevision.Should().Throw<ArgumentOutOfRangeException>();
    }
}
