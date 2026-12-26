using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Checks an authored receipt against its trusted row context and retained facts.</summary>
internal static class AuthoredHitPointPreviewValidation
{
    internal const string OperationKind = "dnd-authored-advancement-level-edit:v1";

    internal static void Validate(AuthoredHitPointPreviewPayload payload, CharacterOperationEvidence row,
        CharacterCompositionValidationContext context, AuthoredAdvancementFacts facts, ContentPack pack)
    {
        var entry = facts.Entries.SingleOrDefault(item => item.EntryId == payload.EntryId);
        if (payload.Version != 1 || payload.CharacterId != context.CharacterId || payload.OwnerId != context.OwnerId
            || payload.RulesetId != context.RulesetId || payload.Content != context.Content
            || payload.RawPackSha256 != context.RawPackSha256 || payload.OperationId != row.OperationId
            || row.OperationKind != OperationKind || payload.ExpectedRevision != row.ExpectedRevision
            || entry is null || entry.ClassElementId != payload.ClassElementId || entry.SelectionId != payload.SelectionId
            || !pack.Elements.TryGetValue(payload.ElementId, out var element)
            || element.Property<HitPointGainComponent>() is not { } mechanic
            || payload.OriginalIntent is null || payload.Gains is null)
        {
            throw Invalid();
        }
        var intent = payload.OriginalIntent;
        if (intent.OperationId != payload.OperationId || intent.ExpectedRevision != payload.ExpectedRevision
            || intent.ExpectedContent != payload.Content || intent.EntryId != payload.EntryId
            || intent.TargetLevel != payload.TargetLevel || intent.NewGains is null
            || payload.TargetLevel is < 2 or > 20 || payload.Gains.Count == 0
            || payload.Gains.Count != intent.NewGains.Count
            || payload.Gains.Any(item => item is null || item.GainId == Guid.Empty)
            || intent.NewGains.Any(item => item is null)
            || payload.Gains.Select(item => item.GainId).Distinct().Count() != payload.Gains.Count
            || payload.Gains.Select(item => item.AttainedLevel).Distinct().Count() != payload.Gains.Count
            || payload.Gains[0].AttainedLevel is < 2 or > 20 || payload.Gains.Count > 19
            || payload.Gains[^1].AttainedLevel != payload.TargetLevel
            || !payload.Gains.Select(item => item.AttainedLevel)
                .SequenceEqual(Enumerable.Range(payload.Gains[0].AttainedLevel, payload.Gains.Count))
            || !payload.Gains.Any(item => item.Method == "application-roll"))
        {
            throw Invalid();
        }
        for (var index = 0; index < payload.Gains.Count; index++)
        {
            var item = payload.Gains[index];
            var input = intent.NewGains[index];
            if (item.AttainedLevel is < 2 or > 20 || item.AttainedLevel != input.AttainedLevel
                || item.Method != input.Method || item.RawInput < 1 || item.RawInput > mechanic.Die
                || item.Method is not ("fixed" or "physical-roll" or "application-roll")
                || item.Method == "fixed" && (item.RawInput != mechanic.Fixed || input.RawInput != mechanic.Fixed)
                || item.Method == "physical-roll" && input.RawInput != item.RawInput
                || item.Method == "application-roll" && input.RawInput is not null)
            {
                throw Invalid();
            }
            var gain = facts.Gains.SingleOrDefault(value => value.GainId == item.GainId);
            if (gain is null || gain.EntryId != entry.EntryId || gain.GrantId != payload.GrantId
                || gain.ElementId != payload.ElementId || gain.AttainedLevel != item.AttainedLevel
                || gain.LastCorrectionOperationId is null
                    && (gain.Kind != item.Method || gain.RawInput != item.RawInput
                        || gain.RollOperationId != (item.Method == "application-roll" ? payload.OperationId : null)))
            {
                throw Invalid();
            }
        }
        var payloadRolls = payload.Gains.Where(item => item.Method == "application-roll")
            .Select(item => item.GainId).ToHashSet();
        var retainedRolls = facts.Gains.Where(gain => gain.Kind == "application-roll"
                && gain.RollOperationId == payload.OperationId
                && gain.LastCorrectionOperationId is null)
            .Select(gain => gain.GainId).ToHashSet();
        var expectedRetainedRolls = payloadRolls.Where(id =>
            facts.Gains.Single(gain => gain.GainId == id).LastCorrectionOperationId is null).ToHashSet();
        if (!expectedRetainedRolls.SetEquals(retainedRolls))
        {
            throw Invalid();
        }
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The authored Hit Point preview does not match the retained operation evidence.");
    }
}
