namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal sealed class FighterMigrationPlanRejectedException(FighterMigrationDiagnostic diagnostic) : Exception
{
    internal FighterMigrationDiagnostic Diagnostic { get; } = diagnostic;
}
