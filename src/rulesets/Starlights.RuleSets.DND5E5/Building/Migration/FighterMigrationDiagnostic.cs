using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal sealed record FighterMigrationDiagnostic(string Category, string Reason, string Path,
    bool Blocking = true, DiagnosticSubject? Subject = null)
{
    internal IReadOnlyList<CharacterMigrationIssue> Issues =>
        [new(Category, Path, Blocking), new(Reason, Path, Blocking)];
}
