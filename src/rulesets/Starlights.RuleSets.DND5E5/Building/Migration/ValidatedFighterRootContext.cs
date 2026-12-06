using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal sealed class ValidatedFighterRootContext
{
    private ValidatedFighterRootContext(ContentPack pack, PreparedFighterMigrationIntent prepared,
        EligibilityResult qualification)
    {
        Pack = pack;
        Entries = Array.AsReadOnly(new[] { prepared.Entry });
        Qualification = qualification;
    }

    internal ContentPack Pack { get; }
    internal IReadOnlyList<FighterAdvancementFacts.ClassEntry> Entries { get; }
    internal FighterAdvancementFacts.ClassEntry Entry => Entries[0];
    internal EligibilityResult Qualification { get; }
    internal bool Active => Qualification.State == EligibilityState.Eligible;
    internal string Occurrence => Entry.GrantOccurrence + "/" + Entry.ClassElementId;

    internal static ValidatedFighterRootContext Create(FighterMigrationArtifacts artifacts,
        PreparedFighterMigrationIntent prepared)
    {
        var pack = artifacts.Target;
        var entry = prepared.Entry;
        if (!Guid.TryParseExact(entry.EntryId, "D", out var id) || id == Guid.Empty || entry.Order != 0
            || entry.ClassLevel != 1 || entry.ClassElementId != FighterMigrationArtifacts.Fighter
            || entry.GrantOccurrence != FighterMigrationArtifacts.Root + "/class"
            || pack.RawPackSha256 != FighterMigrationBaseline.TargetPackDigest
            || !prepared.Choices.TryGetValue(entry.GrantOccurrence, out var root)
            || !root.SequenceEqual([entry.ClassElementId], StringComparer.Ordinal)
            || !pack.Elements.TryGetValue(entry.ClassElementId, out var element)
            || element.Type != "class" || element.SourceId != FighterMigrationArtifacts.SourceId
            || element.Property<FighterAdvancementProperty>() is not { } advancement
            || prepared.ClassChoices.Count > 1
            || prepared.ClassChoices.Any(choice => choice.EntryId != entry.EntryId || choice.DecisionId != "masteries"
                || !choice.GrantPath.SequenceEqual([entry.GrantOccurrence, entry.ClassElementId], StringComparer.Ordinal)
                || choice.Answers.Count > advancement.ClassLevels.Single(level => level.Level == 1).WeaponMasteryChoices
                || choice.Answers.Distinct(StringComparer.Ordinal).Count() != choice.Answers.Count))
        {
            throw Invalid();
        }
        FighterAdvancementReferenceValidator.ValidateClassIntent(pack, FighterMigrationArtifacts.Root, advancement,
            [entry], prepared.ClassChoices);
        var rules = new BuildRules(pack, FighterMigrationArtifacts.TargetBinding);
        var qualification = rules.ValidateInitialMigrationRoot(prepared);
        var active = qualification.State == EligibilityState.Eligible;
        if (active != entry.Active || (active
                ? prepared.OriginalSourceSet == FighterMigrationSourceSetState.ExplicitEmpty
                : prepared.OriginalSourceSet != FighterMigrationSourceSetState.ExplicitEmpty
                    || qualification.State != EligibilityState.Unmet || qualification.Reasons.Count != 1
                    || qualification.Reasons[0].Code != "candidate.source-excluded"))
        {
            throw Invalid();
        }
        return new(pack, prepared, qualification);
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The initial target Fighter root and class intent are not independently established.");
    }
}
