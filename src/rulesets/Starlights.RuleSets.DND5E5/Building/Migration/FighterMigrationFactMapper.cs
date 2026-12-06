namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal static class FighterMigrationFactMapper
{
    // Classification and complete target validation remain the caller's responsibility.
    // Retained compatibility entry point now shares preparation/completion with the planner.
    internal static BuildFacts MapKnownSourceFacts(BuildFacts source, FighterMigrationBaseline baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        baseline.Validate();
        return PrepareKnownSourceIntent(source, baseline.EntryId).Complete(baseline);
    }

    internal static PreparedFighterMigrationIntent PrepareKnownSourceIntent(BuildFacts source, Guid entryId)
    {
        return PreparedFighterMigrationIntent.Prepare(source, entryId);
    }

    internal static BuildFacts CompletePreparedCandidate(
        PreparedFighterMigrationIntent intent, FighterMigrationBaseline baseline)
    {
        ArgumentNullException.ThrowIfNull(intent);
        return intent.Complete(baseline);
    }
}
