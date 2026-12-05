using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

internal static class TestEditAcceptance
{
    internal static readonly EditAcceptanceCandidate Candidate =
        EditAcceptanceCandidate.Create(Guid.Parse("f763952e-8e55-4879-9b1d-278a1fa5d83f"), 0);
}
