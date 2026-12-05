namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal static class FighterMigrationFactMapper
{
    private const string _root = "srd521:character:default";
    private const string _fighter = "srd521:class:fighter";
    private const string _source = "source:srd-5.2.1";
    private const string _mastery = _root + "/class/" + _fighter + "/masteries";

    // Classification and complete target validation remain the caller's responsibility.
    internal static BuildFacts MapKnownSourceFacts(BuildFacts source, FighterMigrationBaseline baseline)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(baseline);
        baseline.Validate();
        if (source.Advancement is not null || source.WieldIntents is not null
            || !source.Choices.TryGetValue(_root + "/class", out var rootAnswers)
            || !rootAnswers.SequenceEqual([_fighter], StringComparer.Ordinal))
        {
            throw Invalid();
        }

        var sourceSet = source.SourceIds switch
        {
            null => FighterMigrationSourceSetState.Defaulted,
            { Count: 0 } => FighterMigrationSourceSetState.ExplicitEmpty,
            { Count: 1 } when source.SourceIds[0] == _source => FighterMigrationSourceSetState.ExplicitSingleton,
            _ => throw Invalid()
        };
        var hasConstitution = source.Inputs.TryGetValue("constitution", out var constitution);
        var hasMastery = source.Choices.TryGetValue(_mastery, out var masteryAnswers);
        var approval = baseline.Approval;
        if (sourceSet != approval.SourceSetAtApproval
            || hasMastery != approval.MasteryPresentAtApproval
            || (hasConstitution
                ? approval.ConstitutionAtApproval.State != FighterMigrationInputState.Present
                    || approval.ConstitutionAtApproval.Value != constitution
                : approval.ConstitutionAtApproval.State != FighterMigrationInputState.Absent)
            || (sourceSet == FighterMigrationSourceSetState.ExplicitEmpty
                ? approval.FighterContextAtApproval.State != FighterMigrationContextState.Invalid
                    || approval.FighterContextAtApproval.Reason != "candidate.source-excluded"
                : approval.FighterContextAtApproval.State != FighterMigrationContextState.Active))
        {
            throw Invalid();
        }

        var choices = source.Choices.Where(pair => pair.Key != _mastery)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var entryId = baseline.EntryId.ToString("D");
        var entry = new FighterAdvancementFacts.ClassEntry(entryId, _fighter, _root + "/class", 0, 1,
            sourceSet != FighterMigrationSourceSetState.ExplicitEmpty);
        FighterAdvancementFacts.ClassChoice[] mastery = hasMastery
            ? [new(entryId, [_root + "/class", _fighter], "masteries", masteryAnswers!)]
            : [];
        var advancement = FighterAdvancementFacts.CreateMigrated([entry], mastery, [], [], baseline);

        return new BuildFacts(choices, source.Inputs, source.Receipts, source.ArmorId, source.WeaponId,
            source.AbilityGeneration, source.OptionOverrides, source.SourceIds ?? [_source], advancement, []);
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The source facts do not match Fighter migration approval provenance.");
    }
}
